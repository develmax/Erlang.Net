using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record HeadSplitFrame(
            int Arity,
            string[] Saved,
            EntryCall Predicate,
            Expr.Case Decision
        );

        // Once split, the source cons need not survive the predicate. Its
        // arguments still in X take priority over their freshly saved copies.
        private HeadSplitFrame? ReadHeadSplitFrame(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }, ..],
                    Body: Expr.Case { Value: Expr.Call test } decision
                } row || row.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable))
            {
                return null;
            }

            var extra = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([head, tail, .. extra]))
            {
                return null;
            }

            string[] saved = [tail.Name, head.Name, .. extra.Reverse().Select(p => p.Name)];
            string[] inputs = [VariableScopeNames.Wildcard, .. extra.Select(p => p.Name)];
            if (ReadEntryCall(test, inputs, saved) is not { SavedInputs: [(0, 1)] } predicate
                || predicate.Moves.Select(m => m.Source).Distinct().Count() != predicate.Moves.Count)
            {
                return null;
            }

            return new(
                function.Arity,
                saved,
                predicate,
                decision
            );
        }

        private BeamSourceLocation EmitHeadSplitPredicate(HeadSplitFrame plan, int empty)
        {
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(plan.Arity, plan.Saved.Length);
            for (int x = plan.Arity - 1; x > 0; x--)
            {
                SaveOutgoingX(x, plan.Saved.Length - x);
            }
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            var test = plan.Predicate;
            owner.EmitOrderedTailMoves(test.Moves, test.Constants, test.SavedInputs);

            return EmitBranchCall(test.Call with { Module = test.Module }, location);
        }

        private void EmitTaggedArgumentPair(
            Atom tag,
            int registerTag,
            int first,
            int second
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(registerTag, first);
            owner.Operand(XRegisterTag, second);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
        }

        private bool TryEmitMembershipFoldFailure(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses is not
                [
                { Patterns: [_, Erlang.Pattern.Variable accumulator] },
                { Guard: null, Patterns: [var emptyPattern, Erlang.Pattern.Variable finished], Body: Expr.Variable result }
                ]
                || !IsEmptyListPattern(emptyPattern) || finished.Name != result.Name || !DistinctBindings(finished)
                || ReadHeadSplitFrame(function) is not { } plan
                || plan.Predicate.Module != ListModuleNames.Module || plan.Predicate.Call.Function != ListModuleNames.Member
                || plan.Predicate.Call.Arguments is not [_, Expr.Variable haystack] || haystack.Name != accumulator.Name
                || plan.Decision.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call update }, Expr.Call recur]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple { Items: [Expr.Variable item, var projected] }]
                        }]
                    } fail
                }
                ]
                || !DistinctBindings(next) || plan.Saved.Contains(next.Name) || item.Name != plan.Saved[1]
                || !IsDirectStateBif(projected, AutoImportNames.Hd, accumulator.Name)
                || !TryResolveOrdinaryCallTarget(fail, out var failModule, allowControlTransfer: true)
                || ReadEntryCall(update, [], plan.Saved) is not { } step
                || step.SavedInputs?.Any(m => m.Source == 0) != false
                || ReadEntryCall(recur, [next.Name], [plan.Saved[0]]) is not { } tail || recur.Arguments.OfType<Expr.Variable>().Count(v => v.Name == next.Name) != 1)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int advance = Label();
            int empty = Label();
            var at = EmitHeadSplitPredicate(plan, empty);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, advance);

            // member/2 returning true proves the spine has a head, even
            // when the entire input was never proved to be a proper list.
            EmitOwnedRecordHeap(6, 0);
            owner.Op(GetHead, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitTaggedArgumentPair(
                tag,
                YRegisterTag,
                1,
                0
            );
            EmitPreparedFrameTail(new EntryCall(
                fail,
                failModule,
                [],
                []
            ), at, plan.Saved.Length);

            Mark(advance);
            owner.EmitOrderedTailMoves(step.Moves, step.Constants, step.SavedInputs);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            var previous = EmitBranchCall(update with { Module = step.Module }, at);
            owner.EmitOrderedTailMoves(tail.Moves, tail.Constants, tail.SavedInputs);
            EmitPreparedFrameTail(tail, previous, 1);

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
