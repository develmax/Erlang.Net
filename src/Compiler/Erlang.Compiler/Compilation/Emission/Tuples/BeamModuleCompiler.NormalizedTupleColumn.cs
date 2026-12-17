using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful alias test can pass the untouched arguments directly.
        // On failure, keep only the columns other than the one being replaced.
        private bool TryEmitNormalizedTupleColumn(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity == 0 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null, Body: Expr.Call fast } direct,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable replacement]
                            },
                            Value: Expr.Call { Arguments: [Expr.Variable selected, ..] } convert
                        } match, Expr.Call slow]
                    }
                } fallback]
                || !IndependentVariables(fallback.Patterns) || !BindActionCall(ref fast)
                || !BindActionCall(ref convert) || !BindActionCall(ref slow)
                || convert.Arguments.Count >= FirstReservedXRegister
                || ReadConstantArguments(convert.Arguments.Skip(1)) is not { } literals)
            {
                return false;
            }

            var inputs = fallback.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int column = Array.FindIndex(inputs, item => item.Name == selected.Name);
            if (column < 0 || direct.Patterns[column] is not AliasPattern alias
                || !TryReadPatternAlias(alias, out var given, out var shape)
                || shape is not Erlang.Pattern.Tuple tuple || !tuple.Items.All(IsEffectWildcard)
                || !IndependentVariables(direct.Patterns.Where((_, i) => i != column), given)
                || !DistinctBindings([.. inputs, replacement]))
            {
                return false;
            }

            var forward = direct.Patterns.Select((item, i) => i == column ? given : (Erlang.Pattern.Variable)item).ToArray();
            inputs[column] = replacement;
            if (!DistinctBindings(forward) || !MatchesVariables(fast.Arguments, forward)
                || !MatchesVariables(slow.Arguments, inputs))
            {
                return false;
            }

            int normalize = Label();
            int bad = Label();
            owner.EmitTupleCheck(column, tuple.Items.Count, normalize);
            EmitPreparedTail(fast, location);
            Mark(normalize);
            int width = function.Arity - 1;
            EmitFrameAllocation(function.Arity, width);
            var reload = new List<(int Destination, int Source)>();
            for (int i = function.Arity - 1; i >= 0; i--)
            {
                if (i != column)
                {
                    SaveOutgoingX(i, reload.Count);
                    reload.Add((i, reload.Count));
                }
            }

            owner.EmitOrderedTailMoves(column == 0 ? [] : [(0, column)],
                literals.Select((literal, index) => (index + 1, literal)).ToList());
            var at = EmitBranchCall(convert, location);
            EmitDetailRecordTest(
                0,
                2,
                accepted,
                bad
            );
            owner.EmitTuplePart(0, 1, column);
            owner.EmitOrderedTailMoves([], [], reload);
            EmitBranchTail(slow, width, at);

            Mark(bad);
            if (match.SourceLine > 0 && (match.SourceLine != at.Line || (match.PreprocessorFile ?? at.File) != at.File))
            {
                owner.EmitLine(new(match.PreprocessorFile ?? at.File, match.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private void EmitSerialInputTuple(IReadOnlyList<(int Input, Term? Constant)> fields, int tag, int destination)
        {
            owner.EmitTupleHeader(tag, fields.Count, destination);
            foreach (var field in fields)
            {
                if (field.Constant is { } value)
                {
                    owner.LiteralOperand(value);
                }
                else
                {
                    owner.Operand(XRegisterTag, field.Input);
                }
            }
        }

        private bool TryEmitSavedInputTupleEffects(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity == 0 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var product },
                        _, .., Expr.Variable result]
                    } sequence
                } row]
                || result.Name != name.Name || !IndependentVariables(row.Patterns) || IsWildcard(name)
                || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), name])
                || ExpandStackRecords(product) is not Expr.Tuple tuple
                || ReadSerialTupleFields(tuple, row.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray()) is not { } fields
                || !fields.Any(field => field.Constant is null))
            {
                return false;
            }

            var effects = new List<Expr.Call>();
            foreach (var expression in sequence.Items.Skip(1).SkipLast(1))
            {
                var source = expression is Expr.Match discard && IsEffectWildcard(discard.Pattern) ? discard.Value : expression;
                if (source is not Expr.Call call || !MatchesVariables(call.Arguments, name) || !BindActionCall(ref call))
                {
                    return false;
                }
                effects.Add(call);
            }

            // The allocation performs the only heap check. The fixed product
            // defines Y0 before any call needs to scan the frame.
            EmitFrameAllocation(function.Arity, 1, fields.Count + 1);
            EmitSerialInputTuple(fields, YRegisterTag, 0);
            var at = location;
            foreach (var call in effects)
            {
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(call, at);
            }
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
