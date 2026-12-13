using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetainedFailure(
            Atom Tag,
            Expr.Call Format,
            Term Prefix,
            Term[] Separator,
            Term Text,
            Expr.Binary Append,
            Expr.Binary Join,
            bool Suffix
        );

        private RetainedFailure? ReadRetainedFailure(Expr body, Erlang.Pattern.Variable value, bool suffix)
        {
            if (body is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Call
                    {
                        Arguments: [
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Binary
                                { Operator: ErlangOperators.Append } append
                            }
                        } join]
                    } format]
                }
                || !TryResolveOrdinaryCallTarget(format, out _)
                || AppendPrefix(separator) is not { Count: > 0 } parts || parts.Any(part => part is not Expr.Literal)
                || (suffix ? append.Left : append.Right) is not Expr.Variable source || source.Name != value.Name
                || !AttributeLiteral.TryNormalizeConstant(suffix ? append.Right : append.Left, out var text))
            {
                return null;
            }

            Term start;
            if (prefix is Expr.Call { Function: AutoImportNames.AtomToList, Arguments: [Expr.Literal { Value: Atom atom }] } convert
                && owner.ResolvesErlangBif(convert))
            {
                start = Term.String(atom.Name);
            }
            else if (!AttributeLiteral.TryNormalizeConstant(prefix, out start) || start is not Cons)
            {
                return null;
            }

            return new(
                tag,
                format,
                start,
                parts.Cast<Expr.Literal>().Select(part => part.Value).ToArray(),
                text,
                append,
                join,
                suffix
            );
        }

        private sealed record RetainedPreparation(
            Expr.Call Query,
            Term Key,
            Atom Missing,
            RetainedFailure Error,
            Expr.Call Convert
        );

        private sealed record RetainedOpenArm(
            Atom Key,
            RetainedPreparation? Preparation,
            Expr.Case Choice,
            Expr.Call Open,
            Term Options,
            Atom Success,
            Expr.Call Effect,
            Term Extra,
            Atom Failure,
            RetainedFailure Error
        );

        private RetainedOpenArm? ReadRetainedOpen(
            Clause row,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable path,
            Erlang.Pattern.Variable config
        )
        {
            if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var body })
            {
                return null;
            }

            RetainedPreparation? prepare = null;
            Erlang.Pattern.Variable[] scope = [input, path, config];
            var selected = path;
            if (body is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal name, Expr.Variable source] } lookup,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var rejected },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable prefix], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call combine }, Expr.Case next]
                        }
                    }]
                }
                && source.Name == config.Name && DistinctBindings([.. scope, prefix, updated])
                && MatchesVariables(combine.Arguments, prefix, path)
                && TryResolveOrdinaryCallTarget(lookup, out _) && TryResolveOrdinaryCallTarget(combine, out _)
                && ReadRetainedFailure(rejected, path, true) is { } error)
            {
                prepare = new(
                    lookup,
                    name.Value,
                    absent,
                    error,
                    combine
                );
                selected = updated;
                scope = [.. scope, prefix, updated];
                body = next;
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable target, var options] } open,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable handle] }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Call { Arguments: [Expr.Variable value, var extra] } effect,
                                Expr.Tuple { Items: [Expr.Literal returned, Expr.Variable kept] }]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom fail }, var ignored] }],
                        Body: var failure
                    }]
                } choice
                || !DistinctBindings([.. scope, handle]) || !IndependentVariables([ignored], scope)
                || target.Name != selected.Name || value.Name != handle.Name || kept.Name != handle.Name
                || ok.Equals(fail) || !ok.Equals(returned.Value) || !TryResolveOrdinaryCallTarget(open, out _)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !AttributeLiteral.TryNormalizeConstant(options, out var option)
                || !AttributeLiteral.TryNormalizeConstant(extra, out var argument)
                || ReadRetainedFailure(failure, selected, false) is not { } fallback)
            {
                return null;
            }

            return new(
                key,
                prepare,
                choice,
                open,
                option,
                ok,
                effect,
                argument,
                fail,
                fallback
            );
        }

        private bool TryEmitRetainedPairEffects(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable config], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable path, Value: Expr.Call normalize },
                        Expr.Case { Value: Expr.Call classify, Clauses: { Count: >= 2 } rows } decision]
                    }
                }]
                || !DistinctBindings(input, config, path) || !MatchesVariables(normalize.Arguments, input)
                || !MatchesVariables(classify.Arguments, path) || !TryResolveOrdinaryCallTarget(normalize, out _)
                || !TryResolveOrdinaryCallTarget(classify, out _))
            {
                return false;
            }

            var arms = new List<RetainedOpenArm>();
            foreach (var row in rows)
            {
                if (ReadRetainedOpen(
                    row,
                    input,
                    path,
                    config
                ) is not { } arm || arms.Any(item => item.Key.Equals(arm.Key)))
                {
                    return false;
                }

                arms.Add(arm);
            }

            var layout = arms.OrderByDescending(arm => arm.Key.Name, StringComparer.Ordinal)
                .Select(arm => (arm, start: Label(), apply: arm.Preparation is null ? 0 : Label(), ok: Label(), error: Label()))
                .ToArray();
            int[] invalid = layout.Select(_ => Label()).ToArray();
            int failed = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(normalize, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(classify, at);
            EmitOptionTable(0, failed, layout.Reverse().Select(entry => ((Term)entry.arm.Key, entry.start)));
            for (int i = 0; i < layout.Length; i++)
            {
                var (arm, start, apply, ok, error) = layout[i];
                var previous = at;
                int saved = arm.Preparation is null ? 1 : 0;
                Mark(start);
                if (arm.Preparation is { } step)
                {
                    ReloadOutgoingY(1, 1);
                    owner.EmitSlotKills([1]);
                    owner.EmitConstant(step.Key, 0);
                    previous = EmitBranchCall(step.Query, previous);
                    owner.EmitAtomTest(0, step.Missing.Name, apply);
                    EmitFailure(step.Error, 0, previous);
                    Mark(apply);
                    ReloadOutgoingY(0, 1);
                    owner.EmitSlotKills([0]);
                    previous = EmitBranchCall(step.Convert, previous);
                    SaveOutgoingX(0, 1);
                    owner.EmitConstant(arm.Options, 1);
                }
                else
                {
                    owner.EmitConstant(arm.Options, 1);
                    owner.EmitSlotKills([1]);
                    ReloadOutgoingY(0, 0);
                }

                previous = EmitBranchCall(arm.Open, previous);
                SaveOutgoingX(0, saved);
                EmitTupleArityGuard(0, 2, invalid[i]);
                owner.EmitTuplePart(0, 0, 0);
                EmitTwoWaySelection(
                    0,
                    invalid[i],
                    arm.Failure,
                    error,
                    arm.Success,
                    ok
                );
                Mark(ok);
                owner.EmitTuplePart(
                    saved,
                    1,
                    0,
                    YRegisterTag
                );
                owner.EmitConstant(arm.Extra, 1);
                if (saved == 0)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                }
                EmitRangeTrim(1, 1);
                EmitBranchCall(arm.Effect, previous);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                Mark(error);
                EmitFailure(arm.Error, 1 - saved, previous);
            }

            for (int i = 0; i < layout.Length; i++)
            {
                Mark(invalid[i]);
                var arm = layout[i].arm;
                if (CaseSourceLocation(arm.Choice) is { } source)
                {
                    owner.EmitLine(source);
                }

                owner.Op(CaseEnd, YRegisterTag, arm.Preparation is null ? 1 : 0);
            }
            Mark(failed);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            void EmitFailure(RetainedFailure plan, int slot, BeamSourceLocation previous)
            {
                if (plan.Suffix)
                {
                    owner.EmitConstant(plan.Text, 1);
                    ReloadOutgoingY(slot, 0);
                    EmitRangeTrim(2, 0);
                }
                else
                {
                    ReloadOutgoingY(slot, 1);
                    EmitRangeTrim(2, 0);
                    owner.EmitConstant(plan.Text, 0);
                }

                owner.EmitArithmeticLine(plan.Append.SourceLine, ref previous);
                EmitAppend();
                EmitOwnedRecordHeap(plan.Separator.Length * ConsHeapWords, 1);
                for (int i = plan.Separator.Length - 1; i >= 0; i--)
                {
                    EmitBranchCons(() => owner.LiteralOperand(plan.Separator[i]), 0, i == 0 ? 1 : 0);
                }

                owner.EmitConstant(plan.Prefix, 0);
                owner.EmitArithmeticLine(plan.Join.SourceLine, ref previous);
                EmitAppend();
                EmitBranchCall(plan.Format, previous);
                EmitTaggedRegisterResult(plan.Tag);
                owner.EmitFrameReturn();
            }
        }
    }
}
