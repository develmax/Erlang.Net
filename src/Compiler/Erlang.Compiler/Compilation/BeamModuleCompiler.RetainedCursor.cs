using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A tail edge that passes all inputs through unchanged preserves
        // their domains. Require an actual guarded seed and reject captures,
        // exported entries and any unguarded caller before annotating a pid.
        private bool IsGuardedReceiverInput(FunctionDefinition function, Expr.Call recur, int input)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(function, function.Arity, Accepts) && seeded;

            bool Accepts(FunctionDefinition caller, Expr.Call site)
            {
                if (ReferenceEquals(site, recur))
                {
                    return true;
                }

                if (site.Arguments[input] is not Expr.Variable variable
                    || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, site)) is not { } clause
                    || !clause.Patterns.OfType<Erlang.Pattern.Variable>().Any(p => p.Name == variable.Name && !IsWildcard(p))
                    || !Proves(clause.Guard, variable.Name))
                {
                    return false;
                }
                seeded = true;

                return true;
            }

            bool Proves(Expr? guard, string variable) => guard switch
            {
                Expr.Binary { Operator: ErlangOperators.AndAlso } both =>
                    Proves(both.Left, variable) || Proves(both.Right, variable),
                Expr.Call { Function: AutoImportNames.IsPid, Arguments: [Expr.Variable operand] } test =>
                    operand.Name == variable && owner.ResolvesErlangBif(test),
                _ => false
            };
        }

        private Action? ReadMatchedMailboxAction(Expr body, Erlang.Pattern.Variable[] parameters)
        {
            // Literal effects from a disabled macro are unobservable.
            if (body is Expr.Sequence { Items: [.., var last] items } && items.SkipLast(1).All(step => step is Expr.Literal))
            {
                body = last;
            }

            if (body is Expr.Call tail && IsMailboxCall(tail))
            {
                var saved = new List<(int Destination, int Source)>();
                for (int i = 0; i < tail.Arguments.Count; i++)
                {
                    if (tail.Arguments[i] is not Expr.Variable argument || Slot(argument) is not int slot)
                    {
                        return null;
                    }
                    saved.Add((i, slot));
                }

                return () =>
                {
                    owner.EmitOrderedTailMoves([], [], saved);
                    EmitBranchTail(tail, parameters.Length, location);
                };
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Call { Arguments: [Expr.Variable argumentValue] } apply,
                        Expr.Binary
                    {
                        Operator: ErlangOperators.Send,
                        Left: Expr.Variable target,
                        Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call produce] }
                    } send]
                }
                || argumentValue.Name != target.Name || Slot(target) is not int retained
                || !IsMailboxCall(apply) || !IsZeroGuardBif(produce) || !owner.ResolvesErlangBif(produce))
            {
                return null;
            }

            return () =>
            {
                // Keep the sole live operand at the high end of the frame.
                int high = parameters.Length - 1;
                if (retained != high)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        retained,
                        YRegisterTag,
                        high
                    );
                }
                if (high != 0)
                {
                    EmitRangeTrim(high, 1);
                }
                ReloadOutgoingY(0, 0);
                var previous = EmitBranchCall(apply, location);
                EmitOwnedRecordHeap(3, 0);
                EmitZeroGuardBif(produce.Function, 0);
                EmitMailboxEnvelope(tag, 0);
                ReloadOutgoingY(0, 0);
                EmitMailboxSend(send, previous);
                owner.EmitFrameReturn(1);
            };

            int? Slot(Expr.Variable value)
            {
                int index = Array.FindIndex(parameters, parameter => parameter.Name == value.Name);

                return index < 0 ? null : parameters.Length - index - 1;
            }
        }

        private bool TryEmitRetainedCursor(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !owner.ReceiveOptimizationEnabled
                || owner.receiveScratchRegisters is not null || function.Arity is 0 or >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null, Patterns: var inputs, Body: var body }]
                || inputs.Any(input => input is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var parameters = inputs.Cast<Erlang.Pattern.Variable>().ToArray();
            var scope = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(scope, parameters))
            {
                return false;
            }

            Expr.Call recur;
            Expr.Binary? relay = null;
            int recipient = -1;
            var tests = new List<(int Index, bool Pid, Action Body)>();
            Atom? tag = null;
            int width = 0;
            int column = -1;
            if (body is Expr.Sequence
                {
                    Items: [
                        Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable message],
                                Body: Expr.Binary
                                {
                                    Operator: ErlangOperators.Send,
                                    Left: Expr.Variable target, Right: Expr.Variable forwarded
                                } send
                            }]
                    },
                        Expr.Call next]
                } && BindOnce(scope, message) && forwarded.Name == message.Name)
            {
                recipient = Array.FindIndex(parameters, parameter => parameter.Name == target.Name);
                if (recipient < 0)
                {
                    return false;
                }
                relay = send;
                recur = next;
            }
            else if (body is Expr.Receive
            {
                Timeout: null, After: null, Clauses: [
                        .., { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Call retry }] rows
            } && rows.Count > 1 && !scope.Contains(other.Name))
            {
                recur = retry;
                foreach (var row in rows.SkipLast(1))
                {
                    if (row is not
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom token }, ..] fields
                            }]
                        } || tag is not null && (!token.Equals(tag) || fields.Count != width)
                        || ReadMatchedMailboxAction(row.Body, parameters) is not { } action)
                    {
                        return false;
                    }
                    var fresh = new HashSet<string>(StringComparer.Ordinal);
                    int input = -1;
                    for (int i = 1; i < fields.Count; i++)
                    {
                        if (IsWildcard(fields[i]) || fields[i] is Erlang.Pattern.Any)
                        {
                            continue;
                        }
                        if (fields[i] is not Erlang.Pattern.Variable member || !fresh.Add(member.Name))
                        {
                            return false;
                        }

                        int index = Array.FindIndex(parameters, parameter => parameter.Name == member.Name);
                        if (index < 0)
                        {
                            continue;
                        }
                        if (input >= 0 || column >= 0 && i != column)
                        {
                            return false;
                        }
                        column = i;
                        input = index;
                    }
                    if (input < 0 || tests.Any(test => test.Index == input))
                    {
                        return false;
                    }
                    tag = token;
                    width = fields.Count;
                    tests.Add((input, IsGuardedReceiverInput(function, recur, input), action));
                }
            }
            else
            {
                return false;
            }
            if (!IsThreadEdge(recur, function) || !MatchesVariables(recur.Arguments, parameters))
            {
                return false;
            }

            int size = parameters.Length;
            int loop = Label();
            int wait = Label();
            EmitFrameAllocation(size, size);
            for (int i = 0; i < size; i++)
            {
                SaveOutgoingX(size - 1 - i, i);
            }

            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            if (tag is not null)
            {
                int otherwise = Label();
                EmitDetailRecordTest(
                    0,
                    width,
                    tag,
                    otherwise
                );
                owner.EmitTuplePart(0, column, 0);
                for (int i = 0; i < tests.Count; i++)
                {
                    var test = tests[i];
                    int skip = i == tests.Count - 1 ? otherwise : Label();
                    int slot = size - 1 - test.Index;
                    if (test.Pid)
                    {
                        owner.Op(ExactEqualTest, LabelTag, skip);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitTypedRegister(slot, PidTypeBits, registerTag: YRegisterTag);
                    }
                    else
                    {
                        EmitReceiveCompare(
                            0,
                            slot,
                            skip,
                            false
                        );
                    }

                    owner.instructions.WriteByte(RemoveMessage);
                    test.Body();
                    Mark(skip);
                }
            }

            // This is a consuming catch-all, not a selective receive retry.
            if (relay is not null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            owner.instructions.WriteByte(RemoveMessage);
            if (relay is not null)
            {
                ReloadOutgoingY(size - 1 - recipient, 0);
                EmitMailboxSend(relay, location);
            }
            for (int i = 0; i < size; i++)
            {
                ReloadOutgoingY(i, size - 1 - i);
            }
            EmitTailLocal(entries[(function.Name, function.Arity)], size, size);
            Mark(wait);
            owner.Op(Wait, LabelTag, loop);

            return true;
        }
    }
}
