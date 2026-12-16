using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record AppendedPair(
            Expr.Call Prefix,
            Expr.Call Suffix,
            Expr.Call First,
            Expr.Call Second
        );

        private static Expr.Call ReadLocatedAppend(Expr.Binary append) =>
            FoldAppendCall(append) with
            {
                PreprocessorFile = append.PreprocessorFile,
                SourceLine = append.PreprocessorLine > 0 ? append.PreprocessorLine : append.SourceLine
            };

        private AppendedPair? ReadAppendedPair(
            Expr first,
            Expr second,
            IReadOnlyList<Expr> result,
            Erlang.Pattern.Variable[] inputs,
            Erlang.Pattern.Variable[] reserved
        )
        {
            if (inputs.Length < 2 || first is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                    }, Value: Expr.Call prefix
                }
                || second is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d]
                    }, Value: Expr.Call suffix
                }
                || result is not [
                    Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable left, Right: Expr.Variable right } one,
                    Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable before, Right: Expr.Variable after } two]
                || !DistinctBindings([.. inputs, .. reserved, a, b, c, d])
                || left.Name != a.Name || before.Name != b.Name || right.Name != c.Name || after.Name != d.Name
                || !MatchesVariables(prefix.Arguments, inputs[..^1]) || !MatchesVariables(suffix.Arguments, inputs[^1])
                || !HasOrdinaryClosedTryTarget(prefix) || !HasOrdinaryClosedTryTarget(suffix)
                || !HasFixedTupleCallResult(prefix, 2) || !HasFixedTupleCallResult(suffix, 2))
            {
                return null;
            }

            return new(
                prefix,
                suffix,
                ReadLocatedAppend(one),
                ReadLocatedAppend(two)
            );
        }

        // Prefix and suffix each return a proven pair. Save only the second
        // element of the first result, then exchange the pending argument
        // for the complete first result. Its slot expires at the first append.
        private BeamSourceLocation EmitAppendedPair(AppendedPair plan, int slot)
        {
            var at = EmitBranchCall(plan.Prefix, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            owner.Op(Swap, YRegisterTag, slot);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(plan.Suffix, at);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(
                slot,
                0,
                2,
                YRegisterTag
            );
            SaveOutgoingX(0, slot);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(plan.First, at);
            owner.EmitTuplePart(
                slot,
                1,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, slot);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, slot);

            return EmitBranchCall(plan.Second, at);
        }

        private bool TryEmitAppendedPair(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var args,
                        Body: Expr.Sequence { Items: [var a, var b, Expr.Tuple output] }
                    }]
                || args.Any(arg => arg is not Erlang.Pattern.Variable)
                || ReadAppendedPair(
                    a,
                    b,
                    output.Items,
                    args.Cast<Erlang.Pattern.Variable>().ToArray(),
                    []
                ) is not { } plan)
            {
                return false;
            }

            EmitFrameAllocation(function.Arity, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(function.Arity - 1, 1);
            EmitAppendedPair(plan, 1);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitOptionalPairList(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [AliasPattern alias],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call call },
                        Expr.Case
                            {
                                Value: Expr.Variable checkedField, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }],
                                    Body: Expr.Tuple { Items: [var brief, Expr.List { Items: [Expr.Variable lone], Tail: null }] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable retained],
                                    Body: Expr.Tuple
                                    {
                                        Items: [var full, Expr.List
                                        {
                                            Items: [
                                    Expr.Variable first, Expr.Variable extra, ..], Tail: null
                                        } all]
                                    }
                                }]
                            }]
                        }
                    }]
                || !TryReadPatternAlias(alias, out var source, out var shape) || shape is not Erlang.Pattern.Tuple record
                || ReadSingleTupleField(record) is not { Field: Erlang.Pattern.Variable field } member
                || !DistinctBindings(source, field, value) || checkedField.Name != field.Name
                || !MatchesVariables(call.Arguments, source) || !BindActionCall(ref call)
                || lone.Name != value.Name || first.Name != value.Name || extra.Name != retained.Name
                || retained.Name != field.Name && !DistinctBindings(
                    source,
                    field,
                    value,
                    retained
                )
                || !TryFoldSourceConstant(brief, out var shortValue) || !TryFoldSourceConstant(full, out var longValue)
                || !TryFoldSourceConstant(all with
                {
                    Items = all.Items.Skip(2).ToArray()
                }, out var suffix))
            {
                return false;
            }

            int more = Label();
            if (!HasProvenRecordInput(
                function,
                0,
                member.Tag.Name,
                record.Items.Count
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    member.Tag,
                    record.Items.Count
                );
            }

            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            EmitBranchCall(call, location);
            owner.EmitTuplePart(
                0,
                member.Index,
                1,
                YRegisterTag
            );
            owner.EmitAtomTest(1, missing.Name, more);
            EmitOwnedRecordHeap(5, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitMatchedPair(shortValue, 0);
            owner.EmitFrameReturn(1);
            Mark(more);
            EmitOwnedRecordHeap(7, 2);
            EmitColumnCons(1, suffix, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            EmitMatchedPair(longValue, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
