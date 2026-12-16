using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairedSelection(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable data, Erlang.Pattern.Variable baseValue],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable original, Value: Expr.Call lookup },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable final, Value: Expr.Case
                            {
                                Value: Expr.Call classify, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom selected }],
                                    Body: Expr.Case
                                    {
                                        Value: Expr.Variable input, Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Tuple
                                            {
                                                Items: [
                                                Expr.Literal { Value: Atom error }, Expr.Call
                                                {
                                                    Arguments: [Expr.Binary
                                                    {
                                                        Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Binary
                                                        {
                                                            Operator: ErlangOperators.Append, Left: var glue, Right: Expr.Binary
                                                            {
                                                                Operator: ErlangOperators.Append, Left: Expr.Variable stored,
                                                                Right: var suffix
                                                            } inner
                                                        }
                                                    } outer]
                                                } format]
                                            }
                                        },
                                        { Guard: null, Patterns: [var any], Body: Expr.Call join }]
                                    }
                                },
                                { Guard: null, Patterns: [var other], Body: Expr.Variable same }]
                            }
                        },
                            Expr.Tuple { Items: [Expr.Variable saved, Expr.Variable result] }]
                    }
                }]
                || !DistinctBindings(
                    key,
                    data,
                    baseValue,
                    original,
                    final
                ) || !IsWildcard(any) || !IsWildcard(other)
                || !MatchesVariables(lookup.Arguments, key, data) || !MatchesVariables(classify.Arguments, original)
                || input.Name != baseValue.Name || stored.Name != original.Name || !MatchesVariables(join.Arguments, baseValue, original)
                || same.Name != original.Name || saved.Name != original.Name || result.Name != final.Name
                || AppendPrefix(glue) is not { Count: > 0 } parts || parts.Any(item => item is not Expr.Literal)
                || !AttributeLiteral.TryNormalizeConstant(suffix, out var end)
                || new[] { lookup, classify, format, join }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            Term start;
            if (prefix is Expr.Call { Function: AutoImportNames.AtomToList, Arguments: [Expr.Literal { Value: Atom atom }] } convert
                && owner.ResolvesErlangBif(convert))
            {
                start = Term.String(atom.Name);
            }
            else if (!AttributeLiteral.TryNormalizeConstant(prefix, out start) || start is not Cons)
            {
                return false;
            }

            int combine = Label();
            int originalOnly = Label();
            EmitFrameAllocation(3, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            var at = EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(classify, at);
            owner.EmitAtomTest(0, selected.Name, originalOnly);
            owner.Op(ExactEqualTest, LabelTag, combine);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(missing.Value);
            owner.EmitConstant(end, 1);
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(0, 0);
            var previous = at;
            owner.EmitArithmeticLine(inner.SourceLine, ref previous);
            EmitAppend();
            EmitOwnedRecordHeap(parts.Count * ConsHeapWords, 1);
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(((Expr.Literal)parts[i]).Value), 0, i == 0 ? 1 : 0);
            }

            owner.EmitConstant(start, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref previous);
            EmitAppend();
            EmitBranchCall(format, previous);
            EmitTaggedRegisterResult(error, 3);
            Finish(2, false);
            Mark(combine);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(join, at);
            EmitOwnedRecordHeap(3, 1);
            Finish(1, false);
            Mark(originalOnly);
            EmitOwnedRecordHeap(3, 0);
            Finish(2, true);

            return true;

            void Finish(int slots, bool unchanged)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(unchanged ? YRegisterTag : XRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
