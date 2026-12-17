using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OrderedPairHead(
            Erlang.Pattern.Variable Left,
            Erlang.Pattern.Variable Key,
            Erlang.Pattern.Variable Right,
            Erlang.Pattern.Variable Value,
            Erlang.Pattern.Variable Tail
        );

        private static OrderedPairHead? ReadOrderedPairHead(Clause row, string operation, bool repeated)
        {
            if (row is not
                {
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable key] },
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable right, Erlang.Pattern.Variable value] }],
                        Tail: Erlang.Pattern.Variable rest
                    }
                    ],
                    Guard: Expr.Binary { Left: Expr.Variable first, Right: Expr.Variable second } guard
                } || operation != guard.Operator || left.Name != first.Name || right.Name != second.Name
                || !DistinctBindings(
                    left,
                    key,
                    right,
                    rest
                )
                || (repeated ? key.Name != value.Name : !DistinctBindings(
                    left,
                    key,
                    right,
                    value,
                    rest
                )))
            {
                return null;
            }

            return new(
                left,
                key,
                right,
                value,
                rest
            );
        }

        private bool TryEmitOrderedPairSpine(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [var first, var second, var step, ..]
                || step is not
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Variable item,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }
                    ],
                    Body: Expr.List
                    {
                        Items: [Expr.Variable kept], Tail: Expr.Call { Module: null, DynamicRemote: false } recurse
                    }
                } || !DistinctBindings(item, head, tail) || kept.Name != head.Name
                || recurse.Function != function.Name || !MatchesVariables(recurse.Arguments, item, tail)
                || !ProvesStructuralValue(function, 0, new RequiredTuple(2)))
            {
                return false;
            }

            if (function.Clauses.Count == 3 && first is
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] }, var nil],
                    Body: Expr.List { Items: [Expr.Tuple tuple], Tail: null }
                } && IsEmptyListPattern(nil) && DistinctBindings(x, y) && MatchesVariables(tuple.Items, x, y)
                && ReadOrderedPairHead(second, ErlangOperators.Less, false) is { } before
                && second.Body is Expr.List { Items: [Expr.Tuple a, Expr.Tuple b], Tail: Expr.Variable rest }
                && MatchesVariables(a.Items, before.Left, before.Key) && MatchesVariables(b.Items, before.Right, before.Value)
                && rest.Name == before.Tail.Name)
            {
                EmitPrependOrCopy(recurse);

                return true;
            }

            if (function.Clauses.Count != 4 || ReadOrderedPairHead(first, ErlangOperators.Greater, true) is not { } above
                || first.Body is not Expr.Call { Arguments: [Expr.Tuple incoming, Expr.Variable skip] } forward
                || !MatchesVariables(incoming.Items, above.Left, above.Key) || skip.Name != above.Tail.Name
                || !TryResolveOrdinaryCallTarget(forward, out var destination)
                || ReadOrderedPairHead(second, ErlangOperators.LessOrEqual, false) is not { } below
                || second.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [Expr.Variable key, Expr.Literal index, Expr.List
                            {
                                Items: [Expr.Tuple current], Tail: Expr.Variable next
                            }]
                        } filter
                    },
                    Expr.List { Items: [Expr.Tuple inserted], Tail: Expr.Variable remaining }
                ]
                } || !DistinctBindings(
                    below.Left,
                    below.Key,
                    below.Right,
                    below.Value,
                    below.Tail,
                    result
                )
                || key.Name != below.Key.Name || !MatchesVariables(current.Items, below.Right, below.Value)
                || next.Name != below.Tail.Name || !MatchesVariables(inserted.Items, below.Left, below.Key)
                || remaining.Name != result.Name || !TryResolveOrdinaryCallTarget(filter, out var module)
                || function.Clauses[3] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable rejected, var empty],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [var format, Expr.List { Items: [Expr.Variable variable], Tail: null }] } report,
                        Expr.Call terminal
                    ]
                    }
                } || IsWildcard(rejected) || !IsEmptyListPattern(empty) || rejected.Name != variable.Name
                || !AttributeLiteral.TryNormalizeConstant(format, out var text)
                || !TryResolveOrdinaryCallTarget(report, out var log)
                || ReadEntryCall(terminal, [], allowControlTransfer: true) is not { } quit)
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int unequal = Label();
            int replace = Label();
            int advance = Label();
            int exhausted = Label();
            owner.EmitNonemptyList(1, exhausted);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitTupleArityGuard(2, 2, advance);
            owner.EmitTuplePart(0, 0, 4);
            owner.EmitTuplePart(0, 1, 5);
            owner.EmitTuplePart(2, 0, 6);
            owner.EmitTuplePart(2, 1, 7);
            owner.Op(ExactEqualTest, LabelTag, unequal);
            owner.Operand(XRegisterTag, 7);
            owner.Operand(XRegisterTag, 5);
            owner.Op(IsLess, LabelTag, replace);
            owner.Operand(XRegisterTag, 6);
            owner.Operand(XRegisterTag, 4);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitRegisterTailTarget(forward with { Module = destination }, 2);
            Mark(unequal);
            // A failed strict comparison on the equal-key path proves the
            // complementary non-strict guard. Other keys need the numeric test.
            owner.Op(IsGreaterOrEqual, LabelTag, advance);
            owner.Operand(XRegisterTag, 6);
            owner.Operand(XRegisterTag, 4);
            Mark(replace);
            EmitFrameAllocation(6, 1);
            SaveOutgoingX(0, 0);
            owner.EmitOrderedTailMoves([(2, 1), (0, 5)], [(1, index.Value)]);
            EmitBranchCall(filter with { Module = module }, location);
            ReturnSavedHead();
            Mark(advance);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(2, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitBranchCall(recurse, location);
            ReturnSavedHead();
            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 1, info);
            EmitFrameAllocation(1, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(text, 0);
            var at = EmitBranchCall(report with { Module = log }, location);
            EmitEntryCallArguments(quit);
            EmitPreparedFrameTail(quit, at, 0);

            return true;
        }

        private void EmitPrependOrCopy(Expr.Call recurse)
        {
            int info = owner.nextLabel - 2;
            int nil = Label();
            int advance = Label();
            owner.EmitNonemptyList(1, nil);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitTupleArityGuard(2, 2, advance);
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(2, 0, 2);
            owner.Op(IsLess, LabelTag, advance);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.instructions.WriteByte(Return);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 1, advance);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.instructions.WriteByte(Return);
            Mark(advance);
            owner.EmitNonemptyList(1, info);
            EmitFrameAllocation(2, 1);
            owner.EmitListParts(
                1,
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitBranchCall(recurse, location);
            ReturnSavedHead();
        }
    }
}
