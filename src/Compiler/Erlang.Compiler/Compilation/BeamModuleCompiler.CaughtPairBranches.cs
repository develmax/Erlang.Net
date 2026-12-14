using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCaughtPairBranches(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom terminal }, ..] } stop,
                {
                    Patterns: [Erlang.Pattern.Variable input, ..], Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call produce },
                        Clauses: [{ Guard: null, Patterns: [var errorPattern], Body: var onError },
                        {
                            Guard: { } guard, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Variable item, Erlang.Pattern.Variable tail]
                            }], Body: var success
                        }]
                    } choice
                } row]
                || !MatchesVariables(produce.Arguments, input) || !TryResolveOrdinaryCallTarget(produce, out var module)
                || !IsUnaryEntryTest(guard, AutoImportNames.IsTuple, item) || !DistinctBindings(input, item, tail))
            {
                return false;
            }

            bool stream = function.Arity == 2;
            Action initial;
            Action accepted;
            Action rejected;
            Atom tag;
            if (stream && row.Guard is null && stop.Patterns[1] is Erlang.Pattern.Variable done && !IsWildcard(done)
                && stop.Body is Expr.Call finish && MatchesVariables(finish.Arguments, done) && TryResolveOrdinaryCallTarget(finish, out var final)
                && row.Patterns[1] is Erlang.Pattern.Variable acc && DistinctBindings(
                    input,
                    acc,
                    item,
                    tail
                )
                && success is Expr.Call { Arguments: [Expr.Variable rest, Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable prior }] } more
                && rest.Name == tail.Name && head.Name == item.Name && prior.Name == acc.Name && TryResolveOrdinaryCallTarget(more, out var target)
                && ReadCaughtPairIdentity(
                    errorPattern,
                    onError,
                    input,
                    acc
                ) is { } unchanged)
            {
                tag = unchanged;
                initial = () =>
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    EmitPreparedTail(finish with { Module = final }, location);
                };
                rejected = () => owner.EmitFrameReturn(2);
                accepted = () =>
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 2);
                    owner.Op(PutList, XRegisterTag, 1);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    EmitPreparedFrameTail(new EntryCall(
                        more,
                        target,
                        [],
                        []
                    ), CallLocation(produce, location), 2);
                };
            }
            else if (!stream && function.Arity == 1 && row.Guard is { } listGuard && IsUnaryEntryTest(listGuard, AutoImportNames.IsList, input)
                && stop.Body is Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal stopTag, var query] }, Expr.Literal sentinel] }
                && ReadContextKey(query, out var endKey)
                && errorPattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom code }, Erlang.Pattern.Variable reason] }
                && DistinctBindings(input, reason)
                && onError is Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal bad, Expr.Variable detail, var lookup] }, var remainder] }
                && reason.Name == detail.Name && ReadContextKey(lookup, out var errorKey) && TryFoldSourceConstant(remainder, out var suffix)
                && success is Expr.Tuple
                {
                    Items: [Expr.Tuple
                    {
                        Items: [Expr.Literal ok,
                    Expr.List { Items: [Expr.Variable result], Tail: null }, var counter]
                    }, Expr.Variable next]
                }
                && result.Name == item.Name && next.Name == tail.Name && ReadContextKey(counter, out var countKey))
            {
                tag = code;
                initial = () =>
                {
                    EmitOwnedRecordHeap(6, 0);
                    EmitContextValue(endKey, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(stopTag.Value);
                    owner.Operand(XRegisterTag, 0);
                    PairWith(sentinel.Value);
                    owner.instructions.WriteByte(Return);
                };
                rejected = () =>
                {
                    EmitOwnedRecordHeap(7, 3);
                    EmitContextValue(errorKey, 0);
                    EmitContextTriple(bad.Value, 2, 0);
                    PairWith(suffix);
                    owner.EmitFrameReturn(1);
                };
                accepted = () =>
                {
                    EmitOwnedRecordHeap(7 + ConsHeapWords, 3);
                    EmitContextValue(countKey, 0);
                    EmitWindowSingleton(XRegisterTag, 1, 1);
                    EmitContextTriple(ok.Value, 1, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                    owner.EmitFrameReturn(1);
                };
            }
            else
            {
                return false;
            }

            int loop = Label();
            int caught = Label();
            int test = Label();
            int invalid = Label();
            owner.EmitAtomTest(0, terminal.Name, loop);
            initial();
            Mark(loop);
            if (!stream)
            {
                EmitProjectionTest(IsList, 0, failure);
            }
            EmitFrameAllocation(function.Arity, function.Arity);
            if (stream)
            {
                SaveOutgoingX(1, 0);
            }
            EnterCatch(function.Arity - 1, caught);
            EmitBranchCall(produce with { Module = module }, location);
            EndCatch(function.Arity - 1, caught);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            if (!stream)
            {
                owner.EmitTuplePart(0, 1, 2);
            }
            owner.EmitAtomTest(1, tag.Name, test);
            rejected();
            Mark(test);
            EmitProjectionTest(IsTuple, 1, invalid);
            accepted();
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            void PairWith(Term second)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(second);
            }
        }

        private static Atom? ReadCaughtPairIdentity(
            Erlang.Pattern pattern,
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable acc
        )
        {
            if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var bound, out var shape)
                && DistinctBindings(input, acc, bound) && body is Expr.Variable returned && bound.Name == returned.Name
                && shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable field] }
                && IndependentVariables(
                    [field],
                    input,
                    acc,
                    bound
                ))
            {
                return key;
            }

            return pattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }
                && DistinctBindings(input, acc, value) && body is Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable detail] }
                && marker.Value.Equals(tag) && detail.Name == value.Name ? tag : null;
        }
    }
}
