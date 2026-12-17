using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Keep the call even if its normal return is unique. Non-returning
        // clauses may raise an exception or perform observable work.
        private Atom? ReadStackSuccessAtom(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call) || !localFunctions[(call.Function, call.Arguments.Count)]
                .Clauses.Any(row => row.Body is Expr.Literal { Value: Atom }) || localFunctions.Keys.Any(owner.IsDeclaredNative))
            {
                return null;
            }

            Atom? result = null;
            foreach (var row in localFunctions[(call.Function, call.Arguments.Count)].Clauses)
            {
                if (NeverReturns(row.Body, []))
                {
                    continue;
                }

                if (ReadResult(row.Body) is not Atom atom || result is not null && !result.Equals(atom))
                {
                    return null;
                }

                result = atom;
            }

            return result;
        }

        // Reduce a value stack by one projection and a chain of tuple constructors.
        // Read only from matched heads, preserving the original list for badmatch.
        private Action<int>? PlanStackCallGroup(StackReduction plan, bool states, bool values)
        {
            if (plan.Result is not { } result || plan.Target.Arguments.Count != ReductionArgumentCount
                || plan.Key is not null || result is not (Expr.Call or Expr.Tuple or Expr.List))
            {
                return null;
            }

            int count = plan.Values.Length;
            int last = count - 1;
            int words = ConsHeapWords;
            int argument = -1;
            Expr.Call? project = null;
            Expr.Call? second = null;
            Expr.Call? combine = null;
            int shared = -1;
            var pipeline = new List<Expr.Call>();
            int[] saved = new int[count];
            int[] source = new int[count];
            List<Action> constructors = [];
            // Two projections over distinct stack entries may also pass
            // the second entry itself. Evaluate the first projection before
            // the second and retain their common operand until its final use.
            if (result is Expr.Call
                {
                    Arguments: [
                    Expr.Call { Arguments: [Expr.Variable initial] } firstCall, Expr.Variable common,
                    Expr.Call { Arguments: [Expr.Variable repeated] } secondCall]
                } outer
                && common.Name == repeated.Name && initial.Name == plan.Values[last].Name
                && (shared = Array.FindIndex(plan.Values, entry => entry.Name == common.Name)) >= 0 && shared < last
                && HasOrdinaryClosedTryTarget(firstCall) && HasOrdinaryClosedTryTarget(secondCall)
                && HasOrdinaryClosedTryTarget(outer))
            {
                saved[shared] = -1;
                argument = last;
                project = firstCall;
                second = secondCall;
                combine = outer;
            }
            else if (ReadMember(result) is null)
            {
                return null;
            }

            if (project is not { } call
                || saved[argument] != 0 || saved[last] != 0)
            {
                return null;
            }

            // Number surviving values in reverse extraction order, below the state cursor.
            int tailSlot = second is null ? 0 : 1;
            int state = tailSlot + 1;
            for (int i = last - 1; i >= 0; i--)
            {
                if (saved[i] != 0)
                {
                    saved[i] = state++;
                }
            }

            return failure =>
            {
                int input = 3;
                int live = ReductionArgumentCount;
                for (int i = 0; i < last; i++)
                {
                    if (i > 0 || !values)
                    {
                        owner.EmitNonemptyList(input, failure);
                    }

                    int next = input;
                    if (i == 0)
                    {
                        next = saved[i] != 0 || i == argument ? live++ : 2;
                    }

                    if (saved[i] != 0 || i == argument)
                    {
                        source[i] = i == 0 ? 2 : live++;
                        owner.EmitListParts(
                            input,
                            XRegisterTag,
                            source[i],
                            XRegisterTag,
                            next
                        );
                    }
                    else
                    {
                        owner.Op(GetTail, XRegisterTag, input);
                        owner.Operand(XRegisterTag, next);
                    }

                    input = next;
                }

                if (last > 0 || !values)
                {
                    owner.EmitNonemptyList(input, failure);
                }

                int frame = state + 5;
                EmitFrameAllocation(live, frame);
                if (tailSlot > 0)
                {
                    EmitFrameInitialization(0, tailSlot);
                }

                for (int i = last - 1; i >= 0; i--)
                {
                    if (saved[i] != 0)
                    {
                        SaveOutgoingX(source[i], saved[i]);
                    }
                }

                int cursor = last == 0 ? frame - 2 : state;
                if (last != 0)
                {
                    SaveOutgoingX(0, cursor);
                }

                int first = last == 0 ? state : state + 1;
                int slot = first;
                for (int x = ReductionArgumentCount - 1; x > 0; x--)
                {
                    if (x != 3 && (x != 2 || last == 0))
                    {
                        SaveOutgoingX(x, slot++);
                    }
                }

                if (argument == last)
                {
                    owner.EmitListParts(
                        input,
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        tailSlot
                    );
                }
                else
                {
                    owner.Op(GetTail, XRegisterTag, input);
                    owner.Operand(YRegisterTag, tailSlot);
                    owner.MoveToX0(XRegisterTag, source[argument]);
                }

                var at = EmitBranchCall(call, location);
                foreach (var stage in pipeline)
                {
                    at = EmitBranchCall(stage, at);
                }

                int released = 0;
                if (second is not null && combine is not null)
                {
                    SaveOutgoingX(0, 0);
                    ReloadOutgoingY(saved[shared], 0);
                    at = EmitBranchCall(second, at);
                    owner.EmitOrderedTailMoves([(2, 0)], [], [(1, saved[shared]), (0, 0)]);
                    // The two projection inputs are now dead. Move the live
                    // tail into their final slot and trim before entering the join.
                    released = saved[shared];
                    owner.MoveRegister(
                        YRegisterTag,
                        tailSlot,
                        YRegisterTag,
                        released
                    );
                    frame -= released;
                    cursor -= released;
                    EmitRangeTrim(released, frame);
                    EmitBranchCall(combine, at);
                }

                var success = constructors.Count == 0 && second is null
                    ? ReadStackSuccessAtom(pipeline.LastOrDefault() ?? call) : null;
                EmitOwnedRecordHeap(words, success is null ? 1 : 0);
                foreach (var construct in constructors)
                {
                    construct();
                }

                owner.instructions.WriteByte(PutList);
                if (success is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(success);
                }

                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitStackHead(
                    (Expr.Call)plan.Target.Arguments[0],
                    cursor,
                    last == 0 && states,
                    true,
                    YRegisterTag
                );
                if (last != 0)
                {
                    ReloadOutgoingY(cursor, 2);
                }

                slot = first - released;
                for (int x = ReductionArgumentCount - 1; x > 0; x--)
                {
                    if (x != 3 && (x != 2 || last == 0))
                    {
                        ReloadOutgoingY(slot++, x);
                    }
                }

                EmitProtectedProjectionTail(plan.Target, frame, location);
            };

            Action? ReadMember(Expr item)
            {
                if (item is Expr.Call { Arguments: [Expr.Call inner] } wrapper && project is null
                    && HasOrdinaryClosedTryTarget(wrapper))
                {
                    if (ReadMember(inner) is not { } output)
                    {
                        return null;
                    }

                    pipeline.Add(wrapper);

                    return output;
                }

                if (item is Expr.Call operation)
                {
                    if (project is not null || operation.Arguments is not [Expr.Variable variable]
                        || !BindActionCall(ref operation)
                        || operation.Module is null && !HasOrdinaryClosedTryTarget(operation))
                    {
                        return null;
                    }

                    argument = Array.FindIndex(plan.Values, entry => entry.Name == variable.Name);
                    if (argument < 0)
                    {
                        return null;
                    }

                    project = operation;

                    return () => owner.Operand(XRegisterTag, 0);
                }

                if (item is Expr.Variable value)
                {
                    int index = Array.FindIndex(plan.Values, entry => entry.Name == value.Name);
                    if (index < 0)
                    {
                        return null;
                    }

                    saved[index] = -1;

                    return () => owner.Operand(YRegisterTag, saved[index]);
                }

                if (TryFoldSourceConstant(item, out var literal))
                {
                    return () => owner.LiteralOperand(literal);
                }

                if (item is Expr.List { Items: [var first], Tail: { } rest } && project is null
                    && first is Expr.Call && rest is Expr.Variable)
                {
                    if (ReadMember(first) is not { } emitHead || ReadMember(rest) is not { } emitTail)
                    {
                        return null;
                    }

                    words += ConsHeapWords;
                    constructors.Add(() =>
                    {
                        owner.instructions.WriteByte(PutList);
                        emitHead();
                        emitTail();
                        owner.Operand(XRegisterTag, 0);
                    });

                    return () => owner.Operand(XRegisterTag, 0);
                }

                // Only the enclosing constructor chain may consume X0.
                // A second independent tuple would require another live register.
                if (item is not Expr.Tuple tuple || project is not null)
                {
                    return null;
                }

                List<Action> fields = [];
                foreach (var field in tuple.Items)
                {
                    if (ReadMember(field) is not { } emit)
                    {
                        return null;
                    }

                    fields.Add(emit);
                }

                if (project is null)
                {
                    return null;
                }

                words += fields.Count + 1;
                constructors.Add(() =>
                {
                    owner.EmitTupleHeader(XRegisterTag, fields.Count);
                    foreach (var emit in fields)
                    {
                        emit();
                    }
                });

                return () => owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
