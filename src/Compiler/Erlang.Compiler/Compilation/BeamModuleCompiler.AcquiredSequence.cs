using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedInputSize(
            Expr.Call Measure,
            Integer Limit,
            EntryCall TooSmall,
            EntryCall Invalid,
            Erlang.Pattern.Variable Size
        );

        // A try-of handler covers the measurement only. Only a resolved
        // iolist_size/1 gives the nonnegative integer proof on the of edge.
        private CheckedInputSize? ReadProtectedInputSize(
            Expr.Try attempt,
            Erlang.Pattern.Variable input,
            out Expr continuation
        )
        {
            continuation = attempt;
            if (attempt is not
                {
                    After: null,
                    Body: Expr.Call { Function: AutoImportNames.IolistSize } measure,
                    Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable size],
                            Body: Expr.If
                            {
                                Clauses: [
                                {
                                    Patterns: [], Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.GreaterOrEqual,
                                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer limit }
                                    },
                                    Body: var accepted
                                },
                                {
                                    Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                    Body: Expr.Call rejected
                                }]
                            }
                        }],
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var reason, var stack] }],
                            Body: Expr.Call invalid
                        }]
                }
                || !IsWildcard(kind) || !IsWildcard(reason) || !IsWildcard(stack)
                || !DistinctBindings(input, size) || size.Name != tested.Name
                || !MatchesVariables(measure.Arguments, input) || !owner.ResolvesErlangBif(measure)
                || ReadEntryCall(rejected, [], allowControlTransfer: true) is not { } onSmall
                || ReadEntryCall(invalid, [], allowControlTransfer: true) is not { } onInvalid)
            {
                return null;
            }

            continuation = accepted;

            return new(
                measure with
                {
                    Module = ErlangModuleNames.Module
                },
                limit,
                onSmall,
                onInvalid,
                size
            );
        }

        private void EmitAcquiredCleanup(
            Expr.Call release,
            BeamSourceLocation at,
            int releaseFailure,
            Term? known,
            Expr.Call? finish
        )
        {
            const int resource = 0;
            int saved = known is null ? 1 : 0;
            int tag = saved + 1;
            int frame = tag + 1;
            owner.Op(TryEnd, YRegisterTag, tag);

            // Both copies of after run outside the protected region.
            // beam_trim packs the normal value into the retired try slot.
            if (known is null)
            {
                ReloadOutgoingY(resource, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    saved,
                    YRegisterTag,
                    tag
                );
                EmitRangeTrim(tag, 1);
            }
            else
            {
                owner.EmitConstant(known, 0);
            }

            var closed = EmitBranchCall(release, at);
            ReloadOutgoingY(0, 0);
            int remaining = known is null ? 1 : frame;
            if (finish is null)
            {
                owner.EmitFrameReturn(remaining);
            }
            else
            {
                EmitProtectedProjectionTail(finish, remaining, closed);
            }

            // On failure keep the raw trace and reason through cleanup.
            // If cleanup fails, its own exception supersedes the original.
            Mark(releaseFailure);
            owner.Op(TryCase, YRegisterTag, tag);
            SaveOutgoingX(1, saved);
            SaveOutgoingX(2, tag);
            if (known is null)
            {
                ReloadOutgoingY(resource, 0);
                EmitRangeTrim(saved, 2);
            }
            else
            {
                owner.EmitConstant(known, 0);
            }

            EmitBranchCall(release, at);
            owner.Op(Raise, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
        }

        private bool TryEmitAcquiredSequence(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.IsInlineFailure || owner.ModuleOptimizationDisabled
                || !owner.SsaTypeInferenceEnabled || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable data], Body: var body }])
            {
                return false;
            }

            CheckedInputSize? gate = null;
            if (body is Expr.Try guarded && (gate = ReadProtectedInputSize(guarded, data, out body)) is null)
            {
                return false;
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable handle, Value: Expr.Call { Arguments.Count: 0 } acquire },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result,
                        Value: Expr.Try
                        {
                            Clauses: [], Catches: [], After: Expr.Call release,
                            Body: Expr.Sequence { Items: [Expr.Call, .., Expr.Call, Expr.Variable returned] } steps
                        }
                    },
                        Expr.Call finish]
                }
                || !DistinctBindings(data, handle, result)
                || !BindColumnCall(ref acquire) || !BindColumnCall(ref release) || !BindColumnCall(ref finish)
                || !MatchesVariables(release.Arguments, handle) || !MatchesVariables(finish.Arguments, result))
            {
                return false;
            }

            // Before the first call the resource is available in X0. On
            // subsequent edges use its saved copy. The retained result can
            // reuse the data slot only if the latter has no later readers.
            // An effectful acquisition still runs when its only normal
            // result is known. In that case both cleanup paths can use
            // the literal and no resource slot is live across the body.
            Term? known = CanUseEntryTypeFacts() ? ReadCheckedArgumentConstant(acquire) : null;
            const int resource = 0;
            int saved = known is null ? 1 : 0;
            int tag = saved + 1;
            int frame = tag + 1;
            int retained = -1;
            int lastUse = -1;
            var plan = new List<EntryCall>();
            foreach (var step in steps.Items.SkipLast(1))
            {
                Expr expression = step;
                if (step is Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: var operation })
                {
                    if (retained >= 0 || value.Name != returned.Name || !DistinctBindings(
                        data,
                        handle,
                        result,
                        value
                    )
                        || gate is not null && new[] { handle, result, value }.Any(binding => binding.Name == gate.Size.Name))
                    {
                        return false;
                    }

                    expression = operation;
                    retained = plan.Count;
                }

                if (expression is not Expr.Call call || !BindColumnCall(ref call))
                {
                    return false;
                }

                if (known is not null)
                {
                    call = call with
                    {
                        Arguments = call.Arguments.Select(item =>
                            item is Expr.Variable binding && binding.Name == handle.Name
                                ? new Expr.Literal(known) : item).ToArray()
                    };
                }

                if (ReadEntryCall(call, plan.Count == 0 && known is null ? [handle.Name] : [],
                    known is null ? [handle.Name, data.Name] : [data.Name]) is not { } entry)
                {
                    return false;
                }

                if (entry.SavedInputs?.Any(move => move.Source == saved) == true)
                {
                    lastUse = plan.Count;
                }

                plan.Add(entry);
            }

            if (retained < 0 || lastUse < 0 || lastUse > retained)
            {
                return false;
            }

            int releaseFailure = Label();
            int small = gate is null ? 0 : Label();
            int malformed = gate is null ? 0 : Label();
            EmitFrameAllocation(1, frame);
            if (known is null)
            {
                owner.EmitSlotKills(gate is null ? [resource, tag] : [resource]);
            }
            else if (gate is null)
            {
                owner.EmitSlotKills([tag]);
            }

            SaveOutgoingX(0, saved);
            var at = location;
            if (gate is not null)
            {
                owner.Op(TryEnter, YRegisterTag, tag);
                owner.Operand(LabelTag, malformed);
                at = EmitBranchCall(gate.Measure, at);
                owner.Op(TryEnd, YRegisterTag, tag);
                owner.Op(IsGreaterOrEqual, LabelTag, small);
                owner.EmitTypedRegister(0, IntegerTypeBits, 0);
                owner.LiteralOperand(gate.Limit);
            }

            at = EmitBranchCall(acquire, at);
            if (known is null)
            {
                SaveOutgoingX(0, resource);
            }

            owner.Op(TryEnter, YRegisterTag, tag);
            owner.Operand(LabelTag, releaseFailure);
            for (int i = 0; i < plan.Count; i++)
            {
                var entry = plan[i];
                owner.EmitOrderedTailMoves(
                    entry.Moves,
                    entry.Constants,
                    entry.SavedInputs,
                    i == lastUse ? [saved] : null
                );
                at = EmitBranchCall(entry.Call, at);
                if (i == retained)
                {
                    SaveOutgoingX(0, saved);
                }
            }

            EmitAcquiredCleanup(
                release,
                at,
                releaseFailure,
                known,
                finish
            );

            if (gate is not null)
            {
                Mark(small);
                EmitEntryCallArguments(gate.TooSmall);
                EmitPreparedFrameTail(gate.TooSmall, location, frame);
                Mark(malformed);
                owner.Op(TryCase, YRegisterTag, tag);
                EmitEntryCallArguments(gate.Invalid);
                EmitPreparedFrameTail(gate.Invalid, location, frame);
            }

            return true;
        }
    }
}
