using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDistinctTupleStream(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable count, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } shape],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable acc], Body: Expr.Call skip
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable initial, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable after }, var empty],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable before, Right: Expr.Literal delta } decrease,
                            Expr.Variable rest, Expr.List { Items: [Expr.Call { Arguments: [Expr.Variable element] } map], Tail: null }]
                    } seed
                },
                {
                    Patterns: [Erlang.Pattern.Variable budget, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable current], Tail: Erlang.Pattern.Variable remaining }, AliasPattern alias],
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable counter, Right: Expr.Literal minimum },
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source] } convert, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, var ignored] }], Body: Expr.Call same },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable fresh], Body: Expr.Call
                            {
                                Arguments: [
                                Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable old, Right: Expr.Literal amount } update,
                                Expr.Variable more, Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable previous }]
                            } different
                        }]
                    }
                },
                { Guard: null, Patterns: [var drop, var discard, Erlang.Pattern.Variable output], Body: Expr.Call { Arguments: [Expr.Variable result] } reverse }]
                || !DistinctBindings(count, tail, acc) || !MatchesVariables(
                    skip.Arguments,
                    count,
                    tail,
                    acc
                )
                || !DistinctBindings(initial, item, after) || !IsEmptyListPattern(empty) || initial.Name != before.Name
                || after.Name != rest.Name || item.Name != element.Name || !TryReadPatternAlias(alias, out var saved, out var pattern)
                || pattern is not Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable match, var unused] }], Tail: var ignoredTail }
                || !IsEffectWildcard(ignoredTail!) || !IsEffectWildcard(unused) || !IsEffectWildcard(ignored)
                || !DistinctBindings(
                    budget,
                    current,
                    remaining,
                    saved,
                    match,
                    fresh
                ) || key.Name != match.Name || budget.Name != counter.Name
                || current.Name != source.Name || !MatchesVariables(
                    same.Arguments,
                    budget,
                    remaining,
                    saved
                )
                || budget.Name != old.Name || remaining.Name != more.Name || head.Name != fresh.Name || previous.Name != saved.Name
                || !IsEffectWildcard(drop) || !IsEffectWildcard(discard) || IsWildcard(output) || output.Name != result.Name
                || !TryResolveOrdinaryCallTarget(reverse, out _) || !HasOrdinaryClosedTryTarget(map)
                || !HasOrdinaryClosedTryTarget(convert) || map.Function != convert.Function
                || !ReturnsTupleColumns(map, 2)
                || shape.Items.Skip(1).Where(field => !IsEffectWildcard(field)).ToArray() is not [Erlang.Pattern.Literal flag]
                || new[] { skip, seed, same, different }.Any(call => call.Function != function.Name || !HasOrdinaryClosedTryTarget(call))
                || !HasOnlyLocalCalls(
                    function,
                    3,
                    (_, site) => ReferenceEquals(skip, site) || ReferenceEquals(seed, site)
                    || ReferenceEquals(same, site) || ReferenceEquals(different, site) || IsNilExpression(site.Arguments[2])
                ))
            {
                return false;
            }

            int dispatch = Label();
            int append = Label();
            int start = Label();
            int done = Label();
            owner.EmitNonemptyList(1, done);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitDetailRecordTest(
                3,
                shape.Items.Count,
                tag,
                dispatch
            );
            owner.EmitTuplePart(3, shape.Items.ToList().IndexOf(flag), 4);
            owner.Op(ExactEqualTest, LabelTag, dispatch);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(flag.Value);
            EmitPreparedTail(skip, location);
            Mark(dispatch);
            owner.EmitNonemptyList(2, start);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 4);
            owner.Op(IsLess, LabelTag, done);
            owner.LiteralOperand(minimum.Value);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(convert, location);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(0, 0, 2);
            owner.Op(ExactEqualTest, LabelTag, append);
            owner.EmitTypedRegister(2, TupleTypeBits);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 3);
            EmitBranchTail(same, 4, at);
            Mark(append);
            EmitCursorArithmetic(update, 1, ref at);
            // Term order also admits non-numbers, so the comparison refines
            // the numeric lower bound without proving an integer input.
            owner.EmitTypedRegister(
                3,
                AnyTypeBits,
                lower: minimum.Value is Integer limit ? TermOrderLowerBound(limit) : null,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(amount.Value);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            EmitBranchTail(different, 4, at);
            Mark(start);
            at = location;
            EmitCursorArithmetic(decrease, 4, ref at);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(delta.Value);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(map, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 1);
            EmitBranchTail(seed, 2, at);
            Mark(done);
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(reverse, location);

            return true;
        }

        private bool ReturnsTupleColumns(Expr.Call call, int width) =>
            HasOrdinaryClosedTryTarget(call)
            && localFunctions[(call.Function, call.Arguments.Count)] is { IsInlineFailure: false } target
            && target.Clauses.All(row => (row.Body is Expr.Sequence sequence ? sequence.Items[^1] : row.Body) is Expr.Tuple tuple
                && tuple.Items.Count == width && tuple.Items.All(field => field is Expr.Tuple));
    }
}
