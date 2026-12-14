using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedPrefixDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity != 2 || function.Clauses.Count < 4)
            {
                return false;
            }

            var cases = new SortedDictionary<Atom, Expr.Call>(AtomDispatchOrder);
            foreach (var arm in function.Clauses.SkipLast(2))
            {
                if (arm is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable parameter],
                        Body: Expr.Call target
                    } || IsWildcard(parameter) || !MatchesVariables(target.Arguments, parameter)
                    || !HasOrdinaryClosedTryTarget(target) || !cases.TryAdd(key, target))
                {
                    return false;
                }
            }

            var plain = function.Clauses[^2];
            var paired = function.Clauses[^1];
            var continuation = PlanKeySplit(plain, paired, failure) ?? PlanKeyPrefix(plain, paired, failure);
            if (continuation is null)
            {
                return false;
            }

            int fallback = Label();
            var dispatch = cases.Reverse().Select(item => (Tag: item.Key, Call: item.Value, Label: Label())).ToArray();
            EmitLiteralBranches(0, fallback, dispatch.Select(item => ((Term)item.Tag, item.Label)).ToArray());
            foreach (var arm in dispatch)
            {
                Mark(arm.Label);
                owner.MoveToX0(XRegisterTag, 1);
                EmitPreparedTail(arm.Call, location);
            }

            Mark(fallback);
            continuation();

            return true;
        }

        private sealed record KeySplit(
            Expr.Case Choice,
            Expr.Call Split,
            Term Separator,
            Erlang.Pattern.Variable Left,
            Erlang.Pattern.Variable Right,
            Erlang.Pattern.Variable Only,
            Expr PairAction,
            Expr SingleAction
        );

        private KeySplit? ReadKeySplit(Clause row, Erlang.Pattern.Variable source, Erlang.Pattern.Variable[] parameters)
        {
            if (SkipDiscardedRegisterCaseLiterals(row.Body) is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable input, var separator] } split,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }] } both,
                    { Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable only] }] } one]
                } choice
                || source.Name != input.Name || !BindActionCall(ref split) || !TryFoldSourceConstant(separator, out var value)
                || !DistinctBindings([.. parameters, left, right]) || !IndependentVariables([only], parameters))
            {
                return null;
            }

            return new KeySplit(
                choice,
                split,
                value,
                left,
                right,
                only,
                SkipDiscardedRegisterCaseLiterals(both.Body),
                SkipDiscardedRegisterCaseLiterals(one.Body)
            );
        }

        private Action? PlanKeySplit(Clause plain, Clause paired, int failure)
        {
            if (plain.Patterns is not [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value]
                || paired.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable source] }, Erlang.Pattern.Variable data]
                || !IsUnaryBif(plain.Guard, AutoImportNames.IsAtom, key)
                || !IsUnaryBif(paired.Guard, AutoImportNames.IsAtom, tag)
                || ReadKeySplit(plain, value, [key, value]) is not { } primary
                || ReadKeySplit(paired, source, [tag, source, data]) is not { } nested
                || primary.PairAction is not Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call prefix, Right: Expr.Call next }
                || primary.SingleAction is not Expr.List { Items.Count: > 0, Tail: Expr.Call single } list
                || ReadConstantArguments(list.Items) is not { } constants
                || IsWildcard(primary.Only) || !MatchesVariables(single.Arguments, key, primary.Only)
                || !MatchesVariables(prefix.Arguments, primary.Left)
                || !MatchesVariables(
                    next.Arguments,
                    key,
                    primary.Left,
                    primary.Right
                )
                || !HasOrdinaryClosedTryTarget(prefix) || !HasOrdinaryClosedTryTarget(single) || !HasOrdinaryClosedTryTarget(next)
                || nested.PairAction is not Expr.Call { Arguments: [Expr.Tuple context, Expr.Variable left, Expr.Variable original] } consume
                || nested.SingleAction is not Expr.Call direct || !MatchesVariables(direct.Arguments, tag, data)
                || !MatchesVariables(context.Items, tag, nested.Right) || left.Name != nested.Left.Name || original.Name != data.Name
                || !HasOrdinaryClosedTryTarget(consume) || !HasOrdinaryClosedTryTarget(direct))
            {
                return null;
            }

            return () =>
            {
                int shortInput = Label();
                int tuple = Label();
                int shortTuple = Label();
                int badInput = Label();
                int badTuple = Label();
                EmitProjectionTest(IsAtom, 0, tuple);
                EmitFrameAllocation(2, 3);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(0, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(primary.Separator, 1);
                var at = EmitBranchCall(primary.Split, location);

                // Two calls consume the first field, and only the latter
                // consumes the second. Keep both fields until their last use.
                owner.EmitNonemptyList(0, badInput);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
                owner.EmitNonemptyList(1, shortInput);
                owner.EmitListParts(
                    1,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                EmitProjectionTest(IsNil, 1, badInput);
                ReloadOutgoingY(1, 0);
                var prepared = EmitBranchCall(prefix, at);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 3);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(0, 2);
                EmitRangeTrim(2, 1);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(next, prepared);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitAppendTail(1);
                Mark(shortInput);
                EmitProjectionTest(IsNil, 1, badInput);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 0);
                EmitRangeTrim(3, 0);
                EmitBranchCall(single, at);
                EmitOwnedRecordHeap(ConsHeapWords * constants.Length, 1);
                for (int i = constants.Length - 1; i >= 0; i--)
                {
                    EmitBranchCons(() => owner.LiteralOperand(constants[i]), 0, 0);
                }

                owner.EmitFrameReturn(0);
                Mark(tuple);
                owner.EmitTupleCheck(0, 2, failure);
                owner.EmitTuplePart(0, 0, 2);
                EmitProjectionTest(IsAtom, 2, failure);
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitConstant(nested.Separator, 1);
                var split = EmitBranchCall(nested.Split, location);
                EmitProjectList(
                    0,
                    1,
                    2,
                    badTuple
                );
                EmitProjectList(
                    2,
                    3,
                    2,
                    shortTuple
                );
                EmitProjectionTest(IsNil, 2, badTuple);
                EmitOwnedRecordHeap(3, 4);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                ReloadOutgoingY(1, 2);
                EmitProtectedProjectionTail(consume, 2, split);
                Mark(shortTuple);
                EmitProjectionTest(IsNil, 2, badTuple);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(direct, 2, split);
                EmitBinaryCaseFailure(primary.Choice, badInput, 0);
                EmitBinaryCaseFailure(nested.Choice, badTuple, 0);
            };
        }

        private Action? PlanKeyPrefix(Clause plain, Clause paired, int failure)
        {
            if (plain.Patterns is not [Erlang.Pattern.Variable key,
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Tail: Erlang.Pattern.Variable rest }]
                || !DistinctBindings(
                    key,
                    a,
                    b,
                    rest
                ) || !IsUnaryBif(plain.Guard, AutoImportNames.IsAtom, key)
                || SkipDiscardedRegisterCaseLiterals(plain.Body) is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.List { Tail: null } constructed] } lookup,
                    Clauses: [
                    { Guard: null, Patterns: [var empty] } missing,
                    { Guard: null, Patterns: [Erlang.Pattern.Variable name] } found]
                } choice || !IsEmptyListPattern(empty) || !DistinctBindings(
                    key,
                    a,
                    b,
                    rest,
                    name
                )
                || !MatchesVariables(constructed.Items, a, b) || !HasOrdinaryClosedTryTarget(lookup)
                || SkipDiscardedRegisterCaseLiterals(missing.Body) is not Expr.Call direct
                || !MatchesKeyPrefix(direct) || SkipDiscardedRegisterCaseLiterals(found.Body) is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable value,
                    Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Call next }
                } || value.Name != name.Name || !MatchesKeyPrefix(next)
                || AppendPrefix(separator) is not { Count: > 0 } prefix || ReadConstantArguments(prefix) is not { } constants
                || paired.Patterns is not [
                    Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Variable tag,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y], Tail: Erlang.Pattern.Variable tail }]
                },
                    Erlang.Pattern.Variable data]
                || !DistinctBindings(
                    tag,
                    x,
                    y,
                    tail,
                    data
                ) || !IsUnaryBif(paired.Guard, AutoImportNames.IsAtom, tag)
                || SkipDiscardedRegisterCaseLiterals(paired.Body) is not Expr.Call
                {
                    Arguments: [Expr.Tuple context, Expr.List { Tail: null } list, Expr.Variable forwarded]
                } consume || !HasOrdinaryClosedTryTarget(consume) || !MatchesVariables(context.Items, tag, tail)
                || !MatchesVariables(list.Items, x, y) || data.Name != forwarded.Name)
            {
                return null;
            }

            bool proper = owner.SourceModule?.DeclaredNifs is not { Count: > 0 }
                && ProvesProperListReturn(lookup, [], includeCons: true);

            return () =>
            {
                int named = Label();
                int tuple = Label();
                EmitProjectList(
                    1,
                    2,
                    3,
                    tuple
                );
                EmitProjectList(
                    3,
                    4,
                    3,
                    tuple
                );
                EmitProjectionTest(IsAtom, 0, tuple);
                EmitFrameAllocation(5, 5, 2 * ConsHeapWords);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(4, 1);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(2, 3);
                SaveOutgoingX(0, 4);
                EmitFormatCons(
                    XRegisterTag,
                    4,
                    null,
                    0,
                    0
                );
                EmitFormatCons(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0,
                    0
                );
                var at = EmitBranchCall(lookup, location);
                SaveOutgoingX(0, 0);
                owner.Op(IsNil, LabelTag, named);
                if (proper)
                {
                    owner.EmitTypedRegister(0, ProperListTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                Prepare();
                EmitProtectedProjectionTail(direct, 5, at);
                Mark(named);
                Prepare();
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(4, 1);
                EmitBranchCall(next, at);
                EmitOwnedRecordHeap(ConsHeapWords * constants.Length, 1);
                for (int i = constants.Length - 1; i >= 0; --i)
                {
                    EmitBranchCons(() => owner.LiteralOperand(constants[i]), 0, i == 0 ? 1 : 0);
                }

                ReloadOutgoingY(0, 0);
                EmitAppendTail(1);

                // Keep original X0 and X1 until all head tests succeed so
                // failure still reports the original function arguments.
                Mark(tuple);
                owner.EmitTupleCheck(0, 2, failure);
                owner.EmitTuplePart(0, 1, 2);
                EmitProjectList(
                    2,
                    3,
                    2,
                    failure
                );
                owner.EmitNonemptyList(2, failure);
                owner.EmitTuplePart(0, 0, 4);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    2
                );
                EmitProjectionTest(IsAtom, 4, failure);
                EmitOwnedRecordHeap(3 + 2 * ConsHeapWords, 6);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 4);
                owner.Operand(XRegisterTag, 2);
                EmitFormatCons(
                    XRegisterTag,
                    5,
                    null,
                    0,
                    2
                );
                EmitFormatCons(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    2,
                    2
                );
                owner.Op(Swap, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                EmitPreparedTail(consume, location);
            };

            bool MatchesKeyPrefix(Expr.Call call) => call.Arguments is
                [Expr.Variable scope, Expr.List { Tail: null } pair, Expr.Variable item]
                && scope.Name == key.Name && item.Name == rest.Name && MatchesVariables(pair.Items, a, b)
                && HasOrdinaryClosedTryTarget(call);

            void Prepare()
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
                EmitFormatCons(
                    YRegisterTag,
                    1,
                    null,
                    0,
                    0
                );
                EmitFormatCons(
                    YRegisterTag,
                    3,
                    XRegisterTag,
                    0,
                    1
                );
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(4, 0);
            }
        }
    }
}
