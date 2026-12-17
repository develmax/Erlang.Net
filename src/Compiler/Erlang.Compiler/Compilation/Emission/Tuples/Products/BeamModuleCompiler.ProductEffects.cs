using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RequiredEffect(Expr.Match Binding, Term Expected, Expr.Call Call);

        private RequiredEffect? ReadRequiredEffect(Expr expression)
        {
            if (expression is not Expr.Match { Pattern: Erlang.Pattern.Literal { Value: var expected }, Value: Expr.Call call } match
                || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }

            return new(match, expected, call with { Module = module });
        }

        private BeamSourceLocation EmitRequiredEffect(
            RequiredEffect effect,
            BeamSourceLocation previous,
            List<Action> failures,
            bool adjacent = false
        )
        {
            var at = EmitBranchCall(effect.Call, previous);
            int failed = Label();
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(effect.Expected);
            failures.Add(() =>
            {
                if (adjacent && effect.Binding.SourceLine == at.Line)
                {
                    Mark(failed);
                    owner.Op(BadMatch, XRegisterTag, 0);
                }
                else
                {
                    EmitColumnMatchFailure(
                        failed,
                        effect.Binding,
                        XRegisterTag,
                        0
                    );
                }
            });

            return at;
        }

        private PairInspection? ReadForwardingInspection(Expr expression, HashSet<string> names)
        {
            if (ReadPairInspection(expression, new HashSet<string>(names, StringComparer.Ordinal)) is not
                {
                    Otherwise: { Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable error }
                } pair || IsWildcard(other) || names.Contains(other.Name) || error.Name != other.Name
                || !BindOnce(names, pair.Value))
            {
                return null;
            }

            return pair;
        }

        private sealed record ProductEffects(
            PairInspection Source,
            PairInspection First,
            Term FirstOptions,
            PairInspection Second,
            Term SecondOptions,
            RequiredEffect Start,
            DeferredListAssembly Prefix,
            EntryCall[] Chain,
            Expr.Call Body,
            string? Target,
            RequiredEffect Finish,
            Expr.Call Finalizer,
            DeferredListAssembly Suffix,
            RequiredEffect[] Cleanup
        );

        private ProductEffects? ReadProductEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                    {
                        Guard: null, Body: var expression, Patterns: [
                    Erlang.Pattern.Variable source, Erlang.Pattern.Variable destination, Erlang.Pattern.Variable options, Erlang.Pattern.Variable context
                ]
                    }] || !DistinctBindings(
                        source,
                        destination,
                        options,
                        context
                    ))
            {
                return null;
            }

            var names = new HashSet<string>([source.Name, destination.Name, options.Name, context.Name], StringComparer.Ordinal);
            Expr.Call? finalizer = null;
            if (ReadForwardingInspection(expression, names) is not { } payload
                || !HasAcquiredProductResult(payload.Read) || !MatchesVariables(payload.Read.Arguments, source, options)
                || ReadForwardingInspection(payload.Body, names) is not { Read.Arguments: [Expr.Variable a, var first] } left
                || a.Name != source.Name || !TryFoldSourceConstant(first, out var firstOptions)
                || ReadForwardingInspection(left.Body, names) is not
                {
                    Read.Arguments: [Expr.Variable b, var second],
                    Body: Expr.Sequence
                    {
                        Items: [
                        var start,
                        Expr.Match { Pattern: Erlang.Pattern.Variable unused, Value: Expr.Call body },
                        var finish, .., Expr.Literal returned
                    ]
                    } sequence
                } right || sequence.Items.Count < 5
                || b.Name != destination.Name || !TryFoldSourceConstant(second, out var secondOptions)
                || ReadRequiredEffect(start) is not { Call.Arguments: [Expr.Variable to, Expr.List prefix] } begin
                || to.Name != right.Value.Name
                || ReadDeferredCells(prefix, e => e is Expr.Variable v && v.Name == context.Name ? new(YRegisterTag, 2) : null)
                    is not { Head.Length: 1 } header
                || !IsWildcard(unused) && !BindOnce(names, unused)
                || body.Arguments is not [Expr.Variable x, Expr.Variable y, var nested, Expr.Variable data]
                || x.Name != left.Value.Name || y.Name != right.Value.Name || data.Name != payload.Value.Name
                || ReadProjectionChain(nested, source.Name) is not { Length: > 0 } chain
                || !TryResolveOrdinaryCallTarget(body, out var target)
                || ReadRequiredEffect(finish) is not { Call.Arguments: [Expr.Variable end, Expr.List suffix] } complete
                || end.Name != right.Value.Name || ReadDeferredCells(suffix, ReadFinalizer) is not { } footer || finalizer is null)
            {
                return null;
            }

            var cleanup = new List<RequiredEffect>();
            for (int i = 3; i < sequence.Items.Count - 1; i++)
            {
                if (ReadRequiredEffect(sequence.Items[i]) is not { Call.Arguments: [Expr.Variable variable] } call
                    || variable.Name != left.Value.Name && variable.Name != right.Value.Name)
                {
                    return null;
                }
                cleanup.Add(call);
            }

            if (cleanup[^1].Expected is not Atom tag || !tag.Equals(returned.Value))
            {
                return null;
            }

            return new(
                payload,
                left,
                firstOptions,
                right,
                secondOptions,
                begin,
                header,
                chain,
                body,
                target,
                complete,
                finalizer,
                footer,
                cleanup.ToArray()
            );

            DeferredCell? ReadFinalizer(Expr item)
            {
                if (finalizer is not null || item is not Expr.Call { Arguments.Count: 0 } call
                    || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return null;
                }
                finalizer = call with { Module = module };

                return new(XRegisterTag, 0);
            }
        }

        private void EmitSavedProductField(int slot, int field, int destination)
        {
            owner.Op(GetTupleElement, YRegisterTag, slot);
            owner.Operand(BeamWire.UnsignedTag, field);
            owner.Operand(YRegisterTag, destination);
        }

        private bool TryEmitProductEffects(FunctionDefinition function)
        {
            if (ReadProductEffects(function) is not { } plan)
            {
                return false;
            }

            var failures = new List<Action>();
            int done = Label();
            EmitGeneralFrame(4, 3, 5);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(plan.Source.Read, location);
            SaveOutgoingX(0, 1);
            EmitProvenTupleTag(
                0,
                plan.Source.Tag,
                2,
                done
            );
            owner.EmitConstant(plan.FirstOptions, 1);
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(plan.First.Read, at);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                done,
                XRegisterTag,
                0,
                plan.First.Tag,
                2
            );
            owner.EmitConstant(plan.SecondOptions, 1);
            ReloadOutgoingY(3, 0);
            EmitFrameInitialization(3, 4);
            at = EmitBranchCall(plan.Second.Read, at);
            owner.EmitRecordTest(
                done,
                XRegisterTag,
                0,
                plan.Second.Tag,
                2
            );

            EmitDeferredCells(plan.Prefix, 1);
            EmitRangeProjection(0, 1, 3);
            EmitFrameInitialization(2, 3);
            ReloadOutgoingY(3, 0);
            at = EmitRequiredEffect(plan.Start, at, failures);

            ReloadOutgoingY(4, 0);
            EmitFrameInitialization(4, 5);
            at = EmitProjectionChain(plan.Chain, at);
            EmitSavedProductField(0, 1, 4);
            EmitSavedRecordField(1, 1, 3);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            EmitFrameInitialization(0, 2);
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(plan.Body with { Module = plan.Target }, at);
            at = EmitBranchCall(plan.Finalizer, at);
            EmitDeferredCells(plan.Suffix, 1);
            ReloadOutgoingY(3, 0);
            at = EmitRequiredEffect(plan.Finish, at, failures);

            for (int i = 0; i < plan.Cleanup.Length; i++)
            {
                var effect = plan.Cleanup[i];
                string input = ((Expr.Variable)effect.Call.Arguments[0]).Name;
                int slot = input == plan.First.Value.Name ? 4 : 3;
                ReloadOutgoingY(slot, 0);
                if (!plan.Cleanup.Skip(i + 1).Any(step => ((Expr.Variable)step.Call.Arguments[0]).Name == input))
                {
                    EmitFrameInitialization(slot, slot + 1);
                }
                at = EmitRequiredEffect(
                    effect,
                    at,
                    failures,
                    i == plan.Cleanup.Length - 1
                );
            }

            Mark(done);
            owner.EmitFrameReturn(5);
            for (int i = failures.Count - 1; i >= 0; i--)
            {
                failures[i]();
            }

            return true;
        }
    }
}
