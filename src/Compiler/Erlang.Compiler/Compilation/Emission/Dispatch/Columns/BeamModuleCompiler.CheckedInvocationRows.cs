using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record VerifiedInvocation(Expr.Match Match, EntryCall Target, Term Expect);

        private VerifiedInvocation[]? ReadVerifiedInvocations(IEnumerable<Expr> items)
        {
            var sequence = new List<VerifiedInvocation>();
            foreach (var item in items)
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call call } match
                    || ReadEntryCall(call, []) is not { } target)
                {
                    return null;
                }

                sequence.Add(new(match, target, expected.Value));
            }

            return sequence.ToArray();
        }

        private BeamSourceLocation EmitVerifiedInvocations(
            VerifiedInvocation[] calls,
            BeamSourceLocation previous,
            List<(VerifiedInvocation Call, int Failure, BeamSourceLocation At)> errors
        )
        {
            foreach (var call in calls)
            {
                EmitEntryCall(call.Target, previous);
                previous = CallLocation(call.Target.Call, previous);
                int failure = Label();
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(call.Expect);
                errors.Add((call, failure, previous));
            }

            return previous;
        }

        private void EmitInvocationFailures(List<(VerifiedInvocation Call, int Failure, BeamSourceLocation At)> errors, BeamSourceLocation at)
        {
            foreach (var (call, failure, checkedAt) in errors.AsEnumerable().Reverse())
            {
                EmitTaggedCallMatchFailure(
                    call.Match,
                    failure,
                    checkedAt,
                    at
                );
                at = checkedAt;
            }
        }

        private bool TryEmitCheckedProjectionBranch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var ignored, var nil], Body: Expr.Sequence
                    {
                        Items: [_, ..,
                    Expr.Case
                        {
                            Value: Expr.Call selector, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }],
                                Body: Expr.Sequence
                                {
                                    Items: [_, ..,
                                Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable retained, var last] }]
                                } result
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable same }]
                        }]
                    } sequence
                }]
                || !IsEffectWildcard(ignored) || !IsEmptyListPattern(nil) || IsWildcard(field)
                || field.Name != retained.Name || IsWildcard(fallback) || fallback.Name != same.Name
                || ReadVerifiedInvocations(sequence.Items.SkipLast(1)) is not { } initial
                || ReadEntryCall(selector, []) is not { } query || !TryFoldSourceConstant(last, out var suffix)
                || ReadVerifiedInvocations(result.Items.SkipLast(1)) is not { } finish)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int passthrough = Label();
            owner.EmitNilTest(XRegisterTag, 1, failure);
            EmitFrameAllocation(0, 1);
            EmitFrameInitialization(0, 1);
            var errors = new List<(VerifiedInvocation, int, BeamSourceLocation)>();
            var at = EmitVerifiedInvocations(initial, location, errors);
            EmitEntryCall(query, at);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                passthrough,
                XRegisterTag,
                0,
                tag,
                2
            );
            at = EmitVerifiedInvocations(finish, CallLocation(selector, at), errors);
            EmitOwnedRecordHeap(4, 0);
            EmitSavedRecordField(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(suffix);
            owner.EmitFrameReturn(1);
            Mark(passthrough);
            owner.EmitFrameReturn(1);
            EmitInvocationFailures(errors, at);

            return true;
        }

        private bool TryEmitCheckedForwardedEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 1 || function.Clauses is not [
                { Guard: null, Body: Expr.Sequence { Items: [Expr.Match check, _, _, .., var result] } sequence } row]
                || !HasUnconditionalParameters(row) || ReadVerifiedInvocations([check]) is not { } initial
                || !TryFoldSourceConstant(result, out var terminal))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters))
            {
                return false;
            }

            var effects = new List<Expr.Call>();
            foreach (var step in sequence.Items.Skip(1).SkipLast(1))
            {
                if (step is not Expr.Call effect || !MatchesVariables(effect.Arguments, parameters)
                    || !TryResolveOrdinaryCallTarget(effect, out var target))
                {
                    return false;
                }

                effects.Add(effect with { Module = target });
            }

            int width = function.Arity;
            EmitBranchFrame(width, 0);
            var errors = new List<(VerifiedInvocation, int, BeamSourceLocation)>();
            var at = EmitVerifiedInvocations(initial, location, errors);
            for (int i = 0; i < effects.Count; i++)
            {
                for (int slot = 0; slot < width; slot++)
                {
                    ReloadOutgoingY(slot, width - slot - 1);
                }

                if (i == effects.Count - 1)
                {
                    EmitRangeTrim(width, 0);
                }

                at = EmitBranchCall(effects[i], at);
            }

            owner.EmitConstant(terminal, 0);
            owner.EmitFrameReturn(0);
            EmitInvocationFailures(errors, at);

            return true;
        }
    }
}
