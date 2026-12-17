using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CallbackPairPlan(Atom Empty, Action<int> Emit);

        private bool TryEmitCallbackPair(FunctionDefinition function, int failure)
        {
            if (ReadCallbackPairDecision(function) is not { } plan)
            {
                return false;
            }

            plan.Emit(failure);

            return true;
        }

        private CallbackPairPlan? ReadCallbackPairDecision(FunctionDefinition function)
        {
            if (function.Arity != 4 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var a, var b, MapPattern
                    {
                        Fields: [
                            { Key: Expr.Literal { Value: Atom disabled }, Value: Erlang.Pattern.Literal { Value: Atom flag } }]
                    }, var c],
                    Body: var immediate
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable handle, AliasPattern options,
                        Erlang.Pattern.Variable input], Body: Expr.Case
                        {
                            Value: Expr.Call lookup, Clauses: [
                            { Guard: null, Patterns: [AliasPattern record], Body: Expr.Case decision },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }], Body: var absent }]
                        } choice
                }]
                || !IndependentVariables([a, b, c]) || !MatchesVariables(lookup.Arguments, handle, key) || !BindActionCall(ref lookup)
                || !TryReadPatternAlias(options, out var map, out var shape)
                || shape is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom selector }, Value: Erlang.Pattern.Variable callback }] }
                || !TryReadPatternAlias(record, out var result, out var tuple) || tuple is not Erlang.Pattern.Tuple fields
                || fields.Items.OfType<Erlang.Pattern.List>().ToArray() is not [
                { Items: [Erlang.Pattern.Variable head], Tail: { } tail } list] || !IsEffectWildcard(tail)
                || !DistinctBindings(
                    key,
                    handle,
                    input,
                    map,
                    callback,
                    result
                )
                || ReadConjuncts(decision.Value) is not [
                    Expr.Call { Arguments: [Expr.Variable test] } predicate, Expr.Call matches, Expr.Call accepts,
                    Expr.Apply
                {
                    Function: Expr.Variable selected, Arguments: [
                        Expr.Variable request, Expr.Variable first, var literal, Expr.Variable second]
                } apply]
                || request.Name != key.Name || selected.Name != callback.Name
                || !MatchesVariables(matches.Arguments, head, input) || !MatchesVariables(accepts.Arguments, map, result)
                || !BindActionCall(ref predicate) || !BindActionCall(ref matches) || !BindActionCall(ref accepts)
                || !ReturnsCheckedBoolean(matches) || !ReturnsCheckedBoolean(accepts) || !TryFoldSourceConstant(literal, out var constant)
                || !ReadBooleanBranches(decision, out var positive, out var negative)
                || positive is not Expr.Tuple { Items: [Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Expr.Variable success] }
                || success.Name != result.Name || !TryFoldSourceConstant(immediate, out var fallback)
                || fallback is not TupleTerm { Items: [Atom { Name: ErlangBooleanAtoms.False }, Atom none] }
                || !TryFoldSourceConstant(negative, out var no) || !fallback.Equals(no)
                || !TryFoldSourceConstant(absent, out var notFound) || !fallback.Equals(notFound))
            {
                return null;
            }

            var flat = new Erlang.Pattern.Tuple(fields.Items.Select(field => ReferenceEquals(field, list) ? head : field).ToArray());
            int width = fields.Items.Count;
            if (ReadFreshRecordFields(flat, [key.Name, handle.Name, input.Name, map.Name, callback.Name, result.Name], out var tag) is not { } columns
                || !columns.TryGetValue(head.Name, out int listColumn) || !columns.TryGetValue(test.Name, out int testColumn)
                || !columns.TryGetValue(first.Name, out int left) || !columns.TryGetValue(second.Name, out int right)
                || testColumn == listColumn || left == listColumn || right == listColumn)
            {
                return null;
            }

            return new(
                none,
                failure =>
            {
                int inspect = Label();
                int more = Label();
                int ready = Label();
                int invalid = Label();
                int missing = Label();
                int denied = Label();
                int badCallback = Label();
                int badLookup = Label();
                owner.Op(IsMap, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    inspect,
                    (disabled, XRegisterTag, 4)
                );
                owner.EmitAtomTest(4, flag.Name, inspect);
                owner.EmitLiteralReturn(fallback);
                Mark(inspect);
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    failure,
                    (selector, XRegisterTag, 4)
                );
                EmitFrameAllocation(5, 6);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(4, 2);
                SaveOutgoingX(3, 3);
                SaveOutgoingX(2, 4);
                SaveOutgoingX(0, 5);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var at = EmitBranchCall(lookup, location);
                SaveOutgoingX(0, 1);
                owner.Op(IsTuple, LabelTag, missing);
                owner.Operand(XRegisterTag, 0);
                EmitTypedProductCheck(badLookup, tag, width);
                owner.EmitTuplePart(0, listColumn, 0);
                owner.EmitNonemptyList(0, badLookup);
                owner.Op(GetHead, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTuplePart(
                    1,
                    testColumn,
                    0,
                    YRegisterTag
                );
                at = EmitBranchCall(predicate, at);
                EmitBooleanChoice(invalid, more, denied);
                Mark(more);
                ReloadOutgoingY(3, 1);
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0, 3]);
                at = EmitBranchCall(matches, at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, denied);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(4, 0);
                EmitFrameInitialization(4, 5);
                at = EmitBranchCall(accepts, at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, denied);
                owner.EmitTuplePart(
                    1,
                    left,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    1,
                    right,
                    3,
                    YRegisterTag
                );
                owner.EmitConstant(constant, 2);
                ReloadOutgoingY(2, 4);
                ReloadOutgoingY(5, 0);
                owner.EmitSlotKills([2, 5]);
                owner.EmitArithmeticLine(apply.SourceLine, ref at);
                owner.Op(CallFun, BeamWire.UnsignedTag, apply.Arguments.Count);
                EmitBooleanChoice(badCallback, ready, denied);
                Mark(ready);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ErlangBooleanAtoms.True)), (YRegisterTag, 1));
                owner.EmitFrameReturn(6);
                EmitGuardValueError(invalid, 6, matches);
                Mark(missing);
                owner.EmitAtomTest(0, miss.Name, badLookup);
                Mark(denied);
                owner.EmitConstant(fallback, 0);
                owner.EmitFrameReturn(6);
                EmitBinaryCaseFailure(decision, badCallback, 0);
                Mark(badLookup);
                if (choice.SourceLine > 0)
                {
                    owner.EmitLine(new BeamSourceLocation(choice.PreprocessorFile ?? location.File, choice.SourceLine));
                }
                owner.Op(CaseEnd, YRegisterTag, 1);
            }
            );
        }

        private bool TryEmitReturnedCallbackPair(FunctionDefinition function)
        {
            if (function.Arity != 5 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var a, Erlang.Pattern.Variable initial, var token, var b, var c],
                    Body: Expr.Tuple { Items: [Expr.Call immediate, var missing] }
                },
                {
                    Guard: null, Patterns: [var d, Erlang.Pattern.Variable handle, Erlang.Pattern.Variable key,
                        Erlang.Pattern.Variable options, Erlang.Pattern.Variable items],
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Erlang.Pattern.Variable value]
                            }],
                            Body: Expr.Tuple pair
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } },
                                Erlang.Pattern.Literal { Value: Atom expected }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable created, Value: Expr.Call generate },
                                    Expr.Tuple { Items: [Expr.Variable result, var none] }]
                            }
                        }]
                    } selection
                }]
                || !IndependentVariables([a, b, c], initial) || IsWildcard(initial)
                || !IndependentVariables(
                    [d],
                    handle,
                    key,
                    options,
                    items,
                    value
                )
                || !IndependentVariables(
                    [d],
                    handle,
                    key,
                    options,
                    items,
                    created
                )
                || !DistinctBindings(
                    handle,
                    key,
                    options,
                    items,
                    value
                ) || IsWildcard(created)
                || !MatchesVariables(immediate.Arguments, initial) || !MatchesVariables(generate.Arguments, handle)
                || !BindActionCall(ref immediate) || !BindActionCall(ref generate)
                || !MatchesVariables(
                    lookup.Arguments,
                    key,
                    handle,
                    options,
                    items
                ) || !HasOrdinaryClosedTryTarget(lookup)
                || !MatchesVariables(pair.Items, key, value) || result.Name != created.Name
                || ReadClosedTuplePatternLiteral(token) is not { } empty
                || !TryFoldSourceConstant(missing, out var fallback) || !TryFoldSourceConstant(none, out var defaultValue)
                || ReadCallbackPairDecision(localFunctions[(lookup.Function, lookup.Arguments.Count)]) is null)
            {
                return false;
            }

            int check = Label();
            int declined = Label();
            int invalid = Label();
            EmitColumnComparison(2, empty, check);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(immediate, location);
            ReturnDefault(fallback);
            Mark(check);
            EmitFrameAllocation(5, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                3
            );
            var at = EmitBranchCall(lookup, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, ErlangBooleanAtoms.True, declined);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 2));
            owner.EmitFrameReturn(2);
            Mark(declined);
            owner.EmitAtomTest(
                2,
                expected.Name,
                invalid,
                AtomTypeBits | TupleTypeBits
            );
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(generate, at);
            ReturnDefault(defaultValue);
            EmitBinaryCaseFailure(selection, invalid, 0);

            return true;

            void ReturnDefault(Term literal)
            {
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(literal);
                owner.EmitFrameReturn(0);
            }
        }
    }
}
