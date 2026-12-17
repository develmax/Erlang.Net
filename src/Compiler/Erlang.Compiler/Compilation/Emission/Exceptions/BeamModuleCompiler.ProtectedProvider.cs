using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedCallReport(Expr.Call Call, EntryCall[] Following, Term Result);

        private ProtectedCallReport? ReadProtectedCallReport(Expr body, params Erlang.Pattern.Variable[] inputs)
        {
            if (body is not Expr.Sequence { Items: [Expr.Call report, .., var output] items }
                || !MatchesVariables(report.Arguments, inputs)
                || !TryResolveOrdinaryCallTarget(report, out _) || !TryFoldSourceConstant(output, out var result))
            {
                return null;
            }

            var effects = new List<EntryCall>();
            foreach (var step in items.Skip(1).SkipLast(1))
            {
                if (step is not Expr.Call call || ReadEntryCall(call, []) is not { } effect)
                {
                    return null;
                }
                effects.Add(effect);
            }

            return new(report, effects.ToArray(), result);
        }

        private void EmitProtectedCallReport(ProtectedCallReport report, BeamSourceLocation at)
        {
            // All handler operands have been restored. No slot remains
            // live after the first call and errors in the handler propagate.
            if (report.Following.Length == 0 && HasLocalLiteralExits(report.Call, [report.Result]))
            {
                EmitRetiredBranch(report.Call, 3, at);

                return;
            }

            EmitRangeTrim(3, 0);
            at = EmitBranchCall(report.Call, at);
            foreach (var follow in report.Following)
            {
                EmitEntryCall(follow, at);
                at = CallLocation(follow.Call, at);
            }
            owner.EmitConstant(report.Result, 0);
            owner.EmitFrameReturn(0);
        }

        // The nullary branch enters with the selected module in X0 and
        // saved in Y1. The unary branch starts a new frame with X0 as the
        // argument and X1 as the selected module.
        private Action? PlanProviderApply(
            Expr.Try attempt,
            Erlang.Pattern.Variable receiver,
            Erlang.Pattern.Variable? argument
        )
        {
            if (attempt is not
                {
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Apply, DynamicRemote: true,
                        Arguments: [Expr.Variable module, Expr.Literal { Value: Atom method }, Expr.List { Tail: null } arguments]
                    } apply,
                    Clauses: [
                        var normal,
                    { Guard: null, Patterns: [Erlang.Pattern.Variable invalid], Body: var rejected }],
                    Catches: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable kind, Erlang.Pattern.Variable reason, Erlang.Pattern.Variable trace]
                        }],
                        Body: var failed
                    }],
                    After: null
                }
                || module.Name != receiver.Name || IsWildcard(receiver)
                || argument is null && arguments.Items.Count != 0
                || argument is not null && (!DistinctBindings(receiver, argument) || !MatchesVariables(arguments.Items, argument)))
            {
                return null;
            }

            var scope = new HashSet<string>(StringComparer.Ordinal) { receiver.Name };
            if (argument is not null)
            {
                scope.Add(argument.Name);
            }
            if (!BindOnce(new(scope), invalid) || !BindOnce(
                new(scope),
                kind,
                reason,
                trace
            )
                || ReadProtectedCallReport(rejected, receiver, invalid) is not { } reject
                || ReadProtectedCallReport(
                    failed,
                    receiver,
                    kind,
                    reason,
                    trace
                ) is not { } crash)
            {
                return null;
            }

            Action<int> check;
            if (normal is
                {
                    Guard: Expr.Call { Function: AutoImportNames.IsList } test, Patterns: [Erlang.Pattern.Variable value],
                    Body: Expr.Variable unchanged
                } && !IsWildcard(value) && !scope.Contains(value.Name) && owner.ResolvesErlangBif(test)
                && MatchesVariables(test.Arguments, value) && unchanged.Name == value.Name)
            {
                check = miss => EmitProjectionTest(IsList, 0, miss);
            }
            else if (normal is
            {
                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }], Body: Expr.Literal output
            } && output.Value.Equals(tag))
            {
                check = miss => owner.EmitAtomTest(0, tag.Name, miss);
            }
            else
            {
                return null;
            }

            return () =>
            {
                int arity = arguments.Items.Count;
                int miss = Label();
                int handler = Label();
                if (argument is not null)
                {
                    EmitGeneralFrame(2, 2, 3);
                    SaveOutgoingX(1, 1);
                }
                owner.Op(TryEnter, YRegisterTag, 2);
                owner.Operand(LabelTag, handler);
                owner.EmitConstant(method, arity + 1);
                owner.EmitCallLine(apply, location);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, arity);
                owner.Op(TryEnd, YRegisterTag, 2);
                check(miss);
                owner.EmitFrameReturn(3);
                Mark(miss);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(1, 0);
                var at = CallLocation(apply, location);
                EmitProtectedCallReport(reject, at);
                Mark(handler);
                owner.Op(TryCase, YRegisterTag, 2);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(1, 2);
                owner.MoveToX0(XRegisterTag, 2);
                owner.instructions.WriteByte(BuildStacktrace);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(1, 0);
                EmitProtectedCallReport(crash, at);
            };
        }
    }
}
