using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<int>? PlanCheckedStackProjection(StackReduction plan, bool states, bool values)
        {
            if (plan.Result is not { } result || plan.Key is not null)
            {
                return null;
            }

            // V = begin Shape = Input, Field end, Product(V).
            // Keep the throwing match at its source location, and replace
            // only the single fresh binding inside a total product.
            if (result is Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable alias, Value: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Tuple tuple }, Expr.Variable selected]
                        } check
                    }, var product]
                }
                && !IsWildcard(alias) && IsFreshReductionBinding(plan, alias.Name)
                && !Semantics.Variables(tuple).Contains(alias.Name)
                && tuple.Items.OfType<Erlang.Pattern.Variable>().Any(field => field.Name == selected.Name && !IsWildcard(field)))
            {
                int occurrences = 0;
                bool valid = true;
                Expr substituted = Substitute(ExpandStackRecords(product));

                return valid && occurrences == 1
                    ? PlanStackFieldProjection(plan with
                    {
                        Result = substituted
                    }, states, values)
                    : null;

                Expr Substitute(Expr item)
                {
                    if (item is Expr.Variable variable && variable.Name == alias.Name)
                    {
                        occurrences++;

                        return check;
                    }

                    if (item is Expr.Tuple pair)
                    {
                        return pair with
                        {
                            Items = pair.Items.Select(Substitute).ToArray()
                        };
                    }

                    valid &= TryFoldSourceConstant(item, out _);

                    return item;
                }
            }

            if (plan.Values is not [var input])
            {
                return null;
            }

            if (result is Expr.Case
                {
                    Value: Expr.Tuple { Items: [Expr.Variable source] }, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var nil] }], Body: var empty },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable captured] }],
                        Body: Expr.Tuple { Items: [var tag, Expr.Variable returned] }
                    }]
                }
                && source.Name == input.Name && IsEmptyListPattern(nil) && !IsWildcard(captured)
                && captured.Name == returned.Name && IsFreshReductionBinding(plan, captured.Name)
                && TryFoldSourceConstant(empty, out var constant) && TryFoldSourceConstant(tag, out var kind))
            {
                return mismatch =>
                {
                    int variable = Label();
                    int complete = Label();
                    ReadInput(mismatch);
                    owner.EmitNilTest(XRegisterTag, 0, variable);
                    owner.EmitConstant(constant, 0);
                    JumpTo(complete);
                    Mark(variable);
                    EmitOwnedRecordHeap(3, ReductionArgumentCount);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(kind);
                    owner.Operand(XRegisterTag, 0);
                    Mark(complete);
                    EmitOwnedRecordHeap(ConsHeapWords, ReductionArgumentCount);
                    owner.Op(PutList, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 3);
                    owner.Operand(XRegisterTag, 3);
                    EmitStackHead(
                        (Expr.Call)plan.Target.Arguments[0],
                        2,
                        states,
                        true
                    );
                    EmitPreparedTail(plan.Target, location);
                };
            }

            if (result is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom key }, ..]
                        } shape, Value: Expr.Variable receiver
                    } checkedTuple,
                Expr.Call { Arguments: [Expr.Variable argument, ..] } invoke]
                }
                || receiver.Name != input.Name || !HasOrdinaryClosedTryTarget(invoke)
                || !IndependentVariables(shape.Items.Skip(1))
                || shape.Items.Skip(1).OfType<Erlang.Pattern.Variable>().Any(item =>
                    !IsWildcard(item) && !IsFreshReductionBinding(plan, item.Name)))
            {
                return null;
            }

            int position = Array.FindIndex(shape.Items.ToArray(), item => item is Erlang.Pattern.Variable field
                && !IsWildcard(field) && field.Name == argument.Name);
            if (position < 0 || invoke.Arguments.Count >= FirstReservedXRegister)
            {
                return null;
            }

            var constants = new List<(int Destination, Term Value)>();
            for (int i = 1; i < invoke.Arguments.Count; i++)
            {
                if (!TryFoldSourceConstant(invoke.Arguments[i], out var term))
                {
                    return null;
                }

                constants.Add((i, term));
            }

            return mismatch =>
            {
                int bad = Label();
                ReadInput(mismatch);
                owner.Op(IsTaggedTuple, LabelTag, bad);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, shape.Items.Count);
                owner.LiteralOperand(key);
                int frame = ReductionArgumentCount - 1;
                EmitFrameAllocation(ReductionArgumentCount, frame);
                SaveOutgoingX(3, 0);
                Transfer(true);
                owner.EmitTuplePart(0, position, 0);
                owner.EmitOrderedTailMoves([], constants);
                EmitBranchCall(invoke, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitStackHead(
                    (Expr.Call)plan.Target.Arguments[0],
                    frame - 2,
                    states,
                    true,
                    YRegisterTag
                );
                Transfer(false);
                EmitProtectedProjectionTail(plan.Target, frame, location);
                EmitColumnMatchFailure(
                    bad,
                    checkedTuple,
                    XRegisterTag,
                    0
                );
            };

            void ReadInput(int mismatch)
            {
                if (!values)
                {
                    owner.EmitNonemptyList(3, mismatch);
                }

                owner.EmitListParts(
                    3,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
            }

            void Transfer(bool saving)
            {
                int slot = 1;
                for (int register = ReductionArgumentCount - 1; register > 0; register--)
                {
                    if (register == 3)
                    {
                        continue;
                    }

                    if (saving)
                    {
                        SaveOutgoingX(register, slot++);
                    }
                    else
                    {
                        ReloadOutgoingY(slot++, register);
                    }
                }
            }
        }
    }
}
