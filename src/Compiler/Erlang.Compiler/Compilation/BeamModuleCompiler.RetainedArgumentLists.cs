using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // In a list argument assembled from all the inputs, each cons
        // can overwrite its head after it has consumed the previous tail.
        // The receive cannot use the old registers after the call.
        private bool TryEmitListArgumentReply(FunctionDefinition function)
        {
            int count = function.Arity;
            if (!CanEmitClosedTryTuple(function) || count is 0 or >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Call
                        {
                            Arguments: [.., Expr.List { Items: [Expr.Call seed, ..], Tail: null } list]
                        } action,
                                Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                                    }], Body: Expr.Variable result
                                }]
                        }]
                    }
                } clause]
                || !IndependentVariables(clause.Patterns, value) || clause.Patterns.Any(IsWildcard) || IsWildcard(value)
                || result.Name != value.Name || !IsImmediateBif(seed) || !BindColumnCall(ref action)
                || !MatchesVariables(list.Items.Skip(1).ToArray(), clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || action.Arguments.Count >= FirstReservedXRegister
                || ReadConstantArguments(action.Arguments.SkipLast(1)) is not { } constants)
            {
                return false;
            }

            EmitFrameAllocation(count, 0, ConsHeapWords * (count + 1));
            EmitNullaryValue(seed, count);
            for (int index = count - 1; index >= 0; index--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, index), index == count - 1 ? null : index + 1, index);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, count), 0, constants.Length);
            for (int index = constants.Length - 1; index >= 0; index--)
            {
                owner.EmitConstant(constants[index], index);
            }

            EmitBranchCall(action, location);
            int scan = Label();
            int skip = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                skip
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(0);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }

        // Reuse a fixed proper list only if every element is passed in its
        // original position. Reject a longer or improper list on the same
        // edge as an early nil, with the original X0 still intact.
        internal bool TryEmitIntactListForward(FunctionDefinition function, int failure)
        {
            // An anonymous lifted function with no environment receives
            // only its explicit arguments. Captured and recursive entries
            // use a different failure convention.
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || recursiveClosure is not (null or { SelfName: null, GuardFailure: null, CaptureCount: 0 })
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: > 0, Tail: null } pattern],
                        Body: var body
                    }]
                || !IndependentVariables(pattern.Items) || pattern.Items.Any(IsWildcard))
            {
                return false;
            }

            if (body is Expr.Sequence { Items.Count: > 0 } prefix && prefix.Items.SkipLast(1).All(item => item is Expr.Literal))
            {
                body = prefix.Items[^1];
            }

            Expr.Call? consumer = null;
            if (body is Expr.Call { Arguments: [Expr.Call producer] } wrapper)
            {
                if (!BindColumnCall(ref wrapper))
                {
                    return false;
                }

                consumer = wrapper;
                body = producer;
            }

            if (body is not Expr.Call tail || !BindColumnCall(ref tail) || tail.Arguments.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var parameters = pattern.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            var constants = new List<(int Destination, Term Value)>();
            int destination = -1;
            for (int index = 0; index < tail.Arguments.Count; index++)
            {
                var operand = tail.Arguments[index];
                if (TryFoldSourceConstant(operand, out var literal))
                {
                    constants.Add((index, literal));
                }
                else if (destination < 0 && operand is Expr.List { Tail: null } list
                    && MatchesVariables(list.Items, parameters))
                {
                    destination = index;
                }
                else
                {
                    return false;
                }
            }

            if (destination < 0)
            {
                return false;
            }

            int cursor = 0;
            foreach (var _ in parameters)
            {
                owner.EmitNonemptyList(cursor, failure);
                owner.Op(GetTail, XRegisterTag, cursor);
                cursor = 1;
                owner.Operand(XRegisterTag, cursor);
            }

            owner.EmitNilTest(XRegisterTag, cursor, failure);
            if (consumer is not null)
            {
                EmitFrameAllocation(1, 0);
            }

            owner.EmitOrderedTailMoves(destination == 0 ? [] : [(destination, 0)], constants);
            if (consumer is null)
            {
                EmitPreparedTail(tail, location);
            }
            else
            {
                var at = EmitBranchCall(tail, location);
                EmitProtectedProjectionTail(consumer, 0, at);
            }

            return true;
        }

        // Nullary no-fail BIFs define X registers directly at their use.
        // Only the original argument spans the two intermediate calls.
        internal bool TryEmitNullaryResultRelay(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable first,
                            Value: Expr.Call { Arguments: [Expr.Call seed] } prepare
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable second,
                            Value: Expr.Call { Arguments: [var marker, Expr.Variable argument] } project
                        },
                            Expr.Call { Arguments: [Expr.Variable initial, Expr.Variable payload, .., Expr.Call last] } tail]
                    }
                }]
                || !DistinctBindings(input, first, second) || argument.Name != first.Name
                || initial.Name != input.Name || payload.Name != second.Name
                || !IsImmediateBif(seed) || !TryFoldSourceConstant(marker, out var constant) || !IsImmediateBif(last)
                || !BindColumnCall(ref prepare) || !BindColumnCall(ref project) || !BindColumnCall(ref tail)
                || tail.Arguments.Count >= FirstReservedXRegister
                || ReadConstantArguments(tail.Arguments.Skip(2).SkipLast(1)) is not { } literals)
            {
                return false;
            }

            EmitBranchFrame(1, 0);
            EmitNullaryValue(seed, 0);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(constant, 0);
            at = EmitBranchCall(project, at);
            EmitNullaryValue(last, tail.Arguments.Count - 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            for (int index = literals.Length - 1; index >= 0; index--)
            {
                owner.EmitConstant(literals[index], index + 2);
            }

            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(tail, 1, at);

            return true;
        }
    }
}
