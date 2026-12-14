using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairConsumer(
            Expr.Call Render,
            Expr.Call Convert,
            Expr.Call Lookup,
            Term Tag
        );

        private PairConsumer? ReadPairConsumer(
            Expr assignment,
            Expr result,
            string projected,
            out Erlang.Pattern.Variable text
        )
        {
            text = null!;
            if (assignment is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable binding,
                    Value: Expr.Call { Arguments: [Expr.Call { Arguments.Count: 2 } render] } convert
                }
                || result is not Expr.Tuple
                {
                    Items: [var kind,
                    Expr.Tuple { Items: [Expr.Call { Arguments: [Expr.Variable input] } lookup, Expr.Variable supplied] }]
                }
                || supplied.Name != binding.Name || input.Name != projected || !TryFoldSourceConstant(kind, out var tag)
                || !BindActionCall(ref render) || !BindActionCall(ref convert) || !BindActionCall(ref lookup))
            {
                return null;
            }

            text = binding;

            return new(
                render,
                convert,
                lookup,
                tag
            );
        }

        private bool TryEmitSelectedPairConsumer(FunctionDefinition function, int failure)
        {
            if (function.Arity != 4 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Tuple test, var skipA, var skipB, var skipC], Body: var immediate },
                {
                    Guard: null, Patterns: [AliasPattern main, Erlang.Pattern.Variable match, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence { Items: [var one, var two, var transform, var final] }
                },
                {
                    Guard: null, Patterns: [AliasPattern other, Erlang.Pattern.Variable input, Erlang.Pattern.Variable c, Erlang.Pattern.Variable d],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable fmt, Erlang.Pattern.Variable values] },
                            Value: Expr.Call fallback
                        }, var apply, var alternate]
                    }
                }]
                || !IsEffectWildcard(skipA) || !IsEffectWildcard(skipB) || !IsEffectWildcard(skipC)
                || ReadSingleTupleField(test) is not { Field: Erlang.Pattern.Literal expected } first
                || !TryFoldSourceConstant(immediate, out var quick)
                || !TryReadPatternAlias(main, out var saved, out var shape) || shape is not Erlang.Pattern.Tuple source
                || source.Items.Count != test.Items.Count || source.Items[first.Index] is not Erlang.Pattern.Variable code
                || ReadFreshRecordFields(source, [saved.Name], out var tag) is not { Count: 2 } columns
                || !tag.Equals(first.Tag) || !columns.TryGetValue(match.Name, out int index) || index == first.Index
                || ReadSelectedRecordAlias(other, tag.Name, test.Items.Count) is not { Item: Erlang.Pattern.Variable field } last
                || last.Field != first.Index || !MatchesVariables(
                    fallback.Arguments,
                    c,
                    input,
                    d,
                    last.State
                )
                || !HasOrdinaryClosedTryTarget(fallback) || !HasFixedTupleCallResult(fallback, 2)
                || ReadPairConsumer(
                    transform,
                    final,
                    code.Name,
                    out var text
                ) is not { } regular
                || ReadAppendedPair(
                    one,
                    two,
                    regular.Render.Arguments,
                    [a, match, b, saved],
                    [code, text]
                ) is not { } pair
                || ReadPairConsumer(
                    apply,
                    alternate,
                    field.Name,
                    out var plain
                ) is not { } secondary
                || !DistinctBindings(
                    last.State,
                    field,
                    input,
                    c,
                    d,
                    fmt,
                    values,
                    plain
                )
                || !MatchesVariables(secondary.Render.Arguments, fmt, values))
            {
                return false;
            }

            int check = Label();
            int unmatched = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                test.Items.Count
            );
            owner.EmitTuplePart(0, first.Index, 4);
            EmitColumnComparison(4, expected.Value, check);
            owner.EmitLiteralReturn(quick);
            Mark(check);
            owner.EmitTuplePart(0, index, 5);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 5);

            // The equality edge makes the projection and parameter interchangeable.
            EmitFrameAllocation(6, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            var at = EmitAppendedPair(pair, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            Consume(regular, at, true);

            Mark(unmatched);
            EmitFrameAllocation(5, 1);
            SaveOutgoingX(4, 0);
            owner.Op(Swap, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            at = EmitBranchCall(fallback, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Consume(secondary, at, false);

            return true;

            void Consume(PairConsumer consumer, BeamSourceLocation previous, bool spare)
            {
                var current = EmitBranchCall(consumer.Render, previous);
                current = EmitBranchCall(consumer.Convert, current);
                if (spare)
                {
                    SaveOutgoingX(0, 1);
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 1);
                }
                else
                {
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                }

                EmitBranchCall(consumer.Lookup, current);
                EmitOwnedRecordHeap(6, 1);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
                EmitMatchedPair(consumer.Tag, 0);
                owner.EmitFrameReturn(1);
            }
        }
    }
}
