using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedRecordUpdate(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [AliasPattern alias],
                        Body: Expr.Sequence
                        {
                            Items: [_, .., Expr.Try
                            {
                                Body: Expr.Call invoke, After: null, Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                            Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable pid, Erlang.Pattern.Variable state]
                                    }],
                                    Guard: var guard, Body: Expr.Sequence
                                    {
                                        Items: [
                                            .., Expr.Match { Pattern: Erlang.Pattern.Variable extra, Value: Expr.Call lookup },
                                            Expr.Call consume, Expr.Call publish,
                                            Expr.Tuple { Items: [var prefix, Expr.RecordUpdate { Value: Expr.Variable prior } update] }]
                                    } success
                                },
                                {
                                    Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                            Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason]
                                    }],
                                    Guard: null, Body: var rejected
                                }],
                                Catches: [
                                    {
                                        Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                        Erlang.Pattern.Variable kind, Erlang.Pattern.Variable caught, var trace]
                                        }],
                                        Guard: Expr.Binary
                                        {
                                            Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                                            Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom excluded }
                                        },
                                        Body: var recovery
                                    }]
                            }]
                        } body
                    }]
                || !TryReadPatternAlias(alias, out var input, out var shape) || shape is not Erlang.Pattern.Tuple record
                || IsWildcard(input) || input.Name != prior.Name || !IsEffectWildcard(trace) || tested.Name != kind.Name
                || ReadRecordExit(record, invoke) is not { } plan || plan.Fields.Length < 3
                || update.Name != plan.Tag.Name || update.Arity != record.Items.Count || update.Arity >= RecordUpdateArityLimit
                || !IsUnaryEntryTest(guard, AutoImportNames.IsPid, pid) || !TryFoldSourceConstant(prefix, out var tag)
                || !MatchesVariables(consume.Arguments, extra) || !IsOrdinaryEffect(consume)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || ReadConstantArguments(lookup.Arguments) is not { } constants
                || constants.Length >= FirstReservedXRegister || !TryResolveOrdinaryCallTarget(publish, out _)
                || publish.Arguments is not [.., Expr.Call value] || !IsImmediateBif(value)
                || !ReadReason(
                    rejected,
                    reason,
                    out var outer,
                    out var inner
                )
                || !ReadReason(
                    recovery,
                    caught,
                    out var caughtOuter,
                    out var caughtInner
                ))
            {
                return false;
            }

            // The final projection dies at apply. The other fields (including
            // the receiver) cross the protected call and feed the last effect.
            int arity = plan.Fields.Length - 1;
            var fields = plan.Fields.Select(pair => (Erlang.Pattern.Variable)record.Items[pair.Position]).ToArray();
            if (plan.Fields[0].Destination != arity || publish.Arguments.Count != arity + 1
                || !DistinctBindings([input, .. fields, pid, state, extra])
                || !DistinctBindings([input, .. fields, reason]) || !DistinctBindings([input, .. fields, kind, caught])
                || !MatchesVariables(publish.Arguments.Take(arity).ToArray(), [.. fields.Skip(1).SkipLast(1), fields[0]]))
            {
                return false;
            }

            for (int i = 1; i <= arity; i++)
            {
                if (plan.Fields[i].Destination != i - 1)
                {
                    return false;
                }
            }

            var changes = new List<(int Field, int Tag, int Register, int Type)>();
            var remaining = new Dictionary<string, (int Slot, int Type)>(StringComparer.Ordinal)
            {
                [pid.Name] = (0, PidTypeBits),
                [state.Name] = (3, 0),
                [extra.Name] = (1, 0)
            };
            foreach (var change in update.Fields.OrderBy(field => field.Index))
            {
                if (change.Value is not Expr.Variable variable || !remaining.Remove(variable.Name, out var saved))
                {
                    return false;
                }

                changes.Add((change.Index, YRegisterTag, saved.Slot, saved.Type));
            }

            if (remaining.Count != 0 || ReadProtectedRecordEffects(body.Items.SkipLast(1), null) is not { } before
                || ReadProtectedRecordEffects(success.Items.SkipLast(4), pid) is not { Count: > 0 } after)
            {
                return false;
            }

            int accepted = Label();
            int denied = Label();
            int handler = Label();
            int recover = Label();
            int invalid = Label();
            int savedInput = arity + 2;
            int token = savedInput + 1;
            int size = token + 1;
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                plan.Tag,
                record.Items.Count
            );
            EmitFrameAllocation(1, size);
            owner.EmitSlotKills([.. Enumerable.Range(0, savedInput), token]);
            SaveOutgoingX(0, savedInput);
            var at = location;
            foreach (var action in before)
            {
                at = action(at);
            }

            for (int i = 0; i < arity; i++)
            {
                EmitSavedTupleField(
                    YRegisterTag,
                    savedInput,
                    plan.Fields[i].Position,
                    savedInput - i - 1
                );
            }

            owner.EmitTuplePart(
                savedInput,
                plan.Fields[arity].Position,
                arity - 1,
                YRegisterTag
            );
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            ReloadFields(arity);
            owner.EmitConstant(plan.Member, arity + 1);
            ReloadOutgoingY(arity, 0);
            var protectedLine = EmitPreparedApply(
                invoke,
                arity,
                null,
                at
            );
            owner.Op(TryEnd, YRegisterTag, token);
            EmitPairOrTripleDispatch(invalid, denied, accepted);

            // The catch tag is dead after try_end. Keep X0 intact through
            // the guard for try_clause, then use the tag slot for state.
            Mark(accepted);
            owner.EmitTuplePart(0, 0, 1);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                2,
                token
            );
            owner.EmitAtomTest(1, ok.Name, invalid);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                1
            );
            owner.Op(IsPid, LabelTag, invalid);
            owner.Operand(YRegisterTag, 1);
            at = protectedLine;
            foreach (var action in after)
            {
                at = action(at);
            }

            for (int i = constants.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(constants[i], i);
            }
            at = EmitBranchCall(lookup, at);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(consume, at);
            EmitNullaryValue(value, arity);
            ReloadFields(arity - 1);
            ReloadOutgoingY(arity, 0);

            // Move the two live low slots over the last consumed fields.
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                arity + 1
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                arity
            );
            EmitRangeTrim(arity, size - arity);
            EmitBranchCall(publish, at);
            EmitOwnedRecordHeap(update.Arity + 4, 0);
            EmitStackRecordUpdate(
                update.Arity,
                savedInput - arity,
                false,
                changes.ToArray()
            );
            EmitCallbackPair(tag);
            owner.EmitFrameReturn(size - arity);

            Mark(denied);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, error.Name, invalid);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitCallbackPair(inner);
            EmitCallbackPair(outer);
            owner.EmitFrameReturn(size);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.EmitAtomTest(
                0,
                excluded.Name,
                recover,
                AtomTypeBits
            );
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(recover);
            EmitOwnedRecordHeap(6, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(caughtInner);
            owner.Operand(XRegisterTag, 1);
            EmitCallbackPair(caughtOuter);
            owner.EmitFrameReturn(size);

            Mark(invalid);
            owner.EmitLine(protectedLine);
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;

            void ReloadFields(int receiver)
            {
                for (int i = arity - 2; i > 0; i--)
                {
                    ReloadOutgoingY(arity - i, i);
                }
                ReloadOutgoingY(arity + 1, receiver);
            }

            static bool ReadReason(
                Expr result,
                Erlang.Pattern.Variable binding,
                out Term outer,
                out Term inner
            )
            {
                outer = inner = null!;

                return result is Expr.Tuple { Items: [var a, Expr.Tuple { Items: [var b, Expr.Variable payload] }] }
                    && payload.Name == binding.Name && TryFoldSourceConstant(a, out outer) && TryFoldSourceConstant(b, out inner);
            }
        }

        private bool IsOrdinaryEffect(Expr.Call call) => TryResolveOrdinaryCallTarget(call, out _)
            || call is { DynamicRemote: false, Function: AutoImportNames.ProcessFlag or AutoImportNames.Link or AutoImportNames.Unlink }
                && owner.ResolvesErlangBif(call);

        private List<Func<BeamSourceLocation, BeamSourceLocation>>? ReadProtectedRecordEffects(
            IEnumerable<Expr> expressions,
            Erlang.Pattern.Variable? input,
            int slot = 1
        )
        {
            var actions = new List<Func<BeamSourceLocation, BeamSourceLocation>>();
            foreach (var expression in expressions)
            {
                if (expression is not Expr.Call call || !IsOrdinaryEffect(call) || call.Arguments.Count >= FirstReservedXRegister)
                {
                    return null;
                }

                var args = new List<(int Register, Term? Literal)>();
                foreach (var arg in call.Arguments)
                {
                    if (input is not null && arg is Expr.Variable variable && variable.Name == input.Name)
                    {
                        args.Add((args.Count, null));
                    }
                    else if (TryFoldSourceConstant(arg, out var literal))
                    {
                        args.Add((args.Count, literal));
                    }
                    else
                    {
                        return null;
                    }
                }

                actions.Add(previous =>
                {
                    foreach (var (register, literal) in args.AsEnumerable().Reverse())
                    {
                        if (literal is null)
                        {
                            ReloadOutgoingY(slot, register);
                        }
                        else
                        {
                            owner.EmitConstant(literal, register);
                        }
                    }

                    return EmitBranchCall(call, previous);
                });
            }

            return actions;
        }

        private void EmitPairOrTripleDispatch(int failure, int pair, int triple)
        {
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, pair);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, triple);
        }

        private bool TryEmitProtectedCallChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var inputs, Body: Expr.Try
                        {
                            After: null, Body: Expr.Call producer, Clauses: var success, Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                            Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var stack]
                                    }],
                                    Body: var failure
                                }]
                        }
                    }]
                || !IsEffectWildcard(stack) || IsWildcard(reason) || !IndependentVariables(inputs, reason)
                || !TryResolveOrdinaryCallTarget(producer, out var module) || module is null or ErlangModuleNames.Module)
            {
                return false;
            }

            if (inputs is [Erlang.Pattern.Variable retained, Erlang.Pattern.Variable temporary, Erlang.Pattern.Variable context]
                && MatchesVariables(
                    producer.Arguments,
                    retained,
                    temporary,
                    context
                )
                && success is [{ Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Call tail }]
                && DistinctBindings(
                    retained,
                    temporary,
                    context,
                    value
                )
                && MatchesVariables(
                    tail.Arguments,
                    retained,
                    value,
                    context
                ) && HasOrdinaryClosedTryTarget(tail)
                && failure is Expr.Tuple result && LocalFunctionEntries.Walk(result).OfType<Expr.Call>().ToArray() is [var recover]
                && MatchesVariables(recover.Arguments, retained, reason) && TryResolveOrdinaryCallTarget(recover, out _)
                && ReadCallArgumentConstructions(
                    [result],
                    -1,
                    new Dictionary<string, int> { [retained.Name] = 0 },
                    inputs: new Dictionary<string, int>(),
                    priorResult: recover
                ) is { } fields)
            {
                // The middle input has no uses on either successor. The
                // ordinary edge needs both other inputs, the catch only one.
                int caught = Label();
                int propagate = Label();
                EmitFrameAllocation(3, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                Enter(2, caught);
                var at = EmitBranchCall(producer, location);
                owner.Op(TryEnd, YRegisterTag, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 0);
                // The local tail edge cannot report a caller location.
                int arity = tail.Arguments.Count;
                EmitTailLocal(owner.LocalCallTarget(tail.Function, arity, entries[(tail.Function, arity)]), arity, 3);

                Mark(caught);
                EmitCaughtClass(2, kind, propagate);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 1);
                ReloadOutgoingY(0, 0);
                EmitBranchCall(recover, at);
                EmitCallArgumentConstructions(fields, -1);
                owner.EmitFrameReturn(1);
                EmitPropagatedCatch(propagate);

                return true;
            }

            if (inputs is not [Erlang.Pattern.Variable input] || IsWildcard(input)
                || producer.Arguments is not [var first, Expr.Variable forwarded, var third] || forwarded.Name != input.Name
                || !TryFoldSourceConstant(first, out var prefix) || !TryFoldSourceConstant(third, out var suffix)
                || success.Count < 2
                || failure is not Expr.Sequence { Items: [Expr.Call report, Expr.Tuple error] }
                || !ReadReportArguments(
                    report,
                    reason,
                    out var a,
                    out var b
                )
                || ReadCallArgumentConstructions(
                    [error],
                    -1,
                    new Dictionary<string, int> { [reason.Name] = 0 },
                    inputs: new Dictionary<string, int>()
                ) is not { } failed)
            {
                return false;
            }

            var choices = new SortedDictionary<Atom, (Expr.Call? Transform, Atom? Tag)>(MapKeyOrder);
            foreach (var row in success)
            {
                if (row.Guard is not null || row.Patterns is not [var pattern])
                {
                    return false;
                }

                if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var entire, out var shape)
                    && shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom keep }, var unused] }
                    && IsEffectWildcard(unused) && DistinctBindings(input, entire)
                    && row.Body is Expr.Variable returned && returned.Name == entire.Name && choices.TryAdd(keep, (null, null)))
                {
                    continue;
                }

                if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable field] }
                    || !DistinctBindings(input, field)
                    || row.Body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Call transform] }
                    || !MatchesVariables(transform.Arguments, field) || !TryResolveOrdinaryCallTarget(transform, out _)
                    || !choices.TryAdd(key, (transform, label)))
                {
                    return false;
                }
            }

            var arms = choices.Reverse().Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
            int handler = Label();
            int raise = Label();
            int rejected = Label();
            EmitFrameAllocation(1, 1);
            Enter(0, handler);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(suffix, 2);
            owner.EmitConstant(prefix, 0);
            var source = EmitBranchCall(producer, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                rejected
            );
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitMembershipSelect(1, rejected, arms.Reverse().Select(arm => ((Term)arm.Key, arm.Target)));
            foreach (var arm in arms)
            {
                Mark(arm.Target);
                if (arm.Value.Transform is { } transform)
                {
                    owner.EmitTuplePart(0, 1, 0);
                    EmitBranchCall(transform, source);
                    EmitTaggedRegisterResult(arm.Value.Tag!);
                }

                owner.EmitFrameReturn(1);
            }

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            SaveOutgoingX(1, 0);
            owner.EmitAtomTest(
                0,
                kind.Name,
                raise,
                AtomTypeBits
            );
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitReportArguments(a, b, YRegisterTag);
            EmitBranchCall(report, source);
            EmitCallArgumentConstructions(failed, -1);
            owner.EmitFrameReturn(1);
            EmitPropagatedCatch(raise);
            // An unmatched of clause is outside the protected region.
            Mark(rejected);
            owner.EmitLine(source);
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;

            void Enter(int slot, int handlerLabel)
            {
                owner.Op(TryEnter, YRegisterTag, slot);
                owner.Operand(LabelTag, handlerLabel);
            }
        }

        private bool ReadReportArguments(
            Expr.Call report,
            Erlang.Pattern.Variable input,
            out Term prefix,
            out Term suffix
        )
        {
            prefix = suffix = null!;

            return report.Arguments is [var first, var second, Expr.List { Items: [Expr.Variable item], Tail: null }]
                && item.Name == input.Name && TryResolveOrdinaryCallTarget(report, out _)
                && TryFoldSourceConstant(first, out prefix) && TryFoldSourceConstant(second, out suffix);
        }

        private void EmitReportArguments(Term prefix, Term suffix, int tag)
        {
            EmitBranchCons(() => owner.Operand(tag, 0), null, 2);
            owner.EmitConstant(suffix, 1);
            owner.EmitConstant(prefix, 0);
        }

        private bool TryEmitNestedReasonTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable outer, Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable inner, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal { Value: Atom kind }, var unused]
                        }]
                    }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } recur
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Literal { Value: Atom stop }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call report,
                            Expr.Call { Arguments: [Expr.Variable saved, var option] } effect, Expr.Literal done]
                    }
                },
                { Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable value], Body: Expr.Call finish }]
                || !IsEffectWildcard(unused) || !IsEffectWildcard(ignored) || !DistinctBindings(outer, inner)
                || !MatchesVariables(recur.Arguments, outer, inner) || recur.Function != function.Name
                || !ReadReportArguments(
                    report,
                    key,
                    out var prefix,
                    out var suffix
                )
                || key.Name != saved.Name || !TryFoldSourceConstant(option, out var literal)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !HasOrdinaryClosedTryTarget(finish)
                || !MatchesVariables(finish.Arguments, value))
            {
                return false;
            }

            // The literal alternative cannot match a tuple. Delay the
            // destructive field projection until both nested tests pass.
            int scalar = Label();
            int fallback = Label();
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 1, 2);
            EmitDetailRecordTest(
                2,
                3,
                tag,
                fallback
            );
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitAtomTest(2, kind.Name, fallback);
            owner.EmitTuplePart(1, 0, 1);
            EmitPreparedTail(recur, location);

            Mark(scalar);
            owner.EmitAtomTest(1, stop.Name, fallback);
            EmitFrameAllocation(1, 1, ConsHeapWords);
            SaveOutgoingX(0, 0);
            EmitReportArguments(prefix, suffix, XRegisterTag);
            var at = EmitBranchCall(report, location);
            owner.EmitConstant(literal, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(effect, at);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn();

            Mark(fallback);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitPreparedTail(finish, location);

            return true;
        }

        private bool TryEmitStacktraceConstructor(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Try
                    {
                        Body: Expr.Call protectedCall, Clauses.Count: 0, After: null,
                        Catches:
                        [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Variable kind, Pattern.Variable reason, Pattern.Variable trace] }],
                                Body: Expr.Tuple result
                            }
                        ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(kind, reason, trace))
            {
                return false;
            }

            string[] inputs = clause.Patterns.Cast<Pattern.Variable>().Select(variable => variable.Name).ToArray();
            if (inputs.Contains(kind.Name) || inputs.Contains(reason.Name) || inputs.Contains(trace.Name)
                || ReadEntryCall(protectedCall, inputs) is not { } invoke || invoke.Module == ErlangModuleNames.Module)
            {
                return false;
            }

            // Only the raw trace is consumed by the handler call. The class and
            // reason survive in Y, including the now-retired try token.
            var saved = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [kind.Name] = 0,
                [reason.Name] = 1
            };
            EntryCall? transform = null;
            if (Rewrite(result) is not { } rewritten || transform is not { } convert
                || ReadCallArgumentConstructions(
                    [rewritten],
                    -1,
                    saved,
                    inputs: new Dictionary<string, int>(StringComparer.Ordinal) { [trace.Name] = 0 }
                ) is not { Live: 1 } arguments)
            {
                return false;
            }

            int handler = Label();
            int token = saved.Count - 1;
            EmitFrameAllocation(EntryCallLiveCount(invoke, inputs), saved.Count);
            EmitFrameInitialization(0, token);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            EmitEntryCall(invoke);
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitFrameReturn(saved.Count);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            for (int register = 0; register < saved.Count; register++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    register,
                    YRegisterTag,
                    register
                );
            }

            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            EmitEntryCall(convert);
            EmitCallArgumentConstructions(arguments, -1);
            owner.EmitFrameReturn(saved.Count);

            return true;

            Expr? Rewrite(Expr expression)
            {
                if (expression is Expr.Tuple tuple)
                {
                    var items = new List<Expr>();
                    foreach (Expr field in tuple.Items)
                    {
                        if (Rewrite(field) is not { } value)
                        {
                            return null;
                        }

                        items.Add(value);
                    }

                    return new Expr.Tuple(items);
                }

                if (expression is Expr.Call { Arguments: [Expr.Variable input] } call
                    && transform is null && input.Name == trace.Name
                    && ReadEntryCall(call, [trace.Name]) is { } target && target.Module != ErlangModuleNames.Module)
                {
                    transform = target;

                    return input;
                }

                return expression is Expr.Variable variable && saved.ContainsKey(variable.Name)
                    || AttributeLiteral.TryNormalizeConstant(expression, out _) ? expression : null;
            }
        }

        private bool TryEmitCaughtPreparedTupleCall(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Tuple tuple },
                                Expr.Catch { Operand: Expr.Call call }
                            ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause) || binding.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(binding.Name))
            {
                return false;
            }

            Expr[] arguments = call.Arguments.ToArray();
            int argument = -1;
            for (int index = 0; index < arguments.Length; index++)
            {
                if (arguments[index] is Expr.Variable variable && variable.Name == binding.Name)
                {
                    if (argument >= 0)
                    {
                        return false;
                    }

                    argument = index;
                }
            }

            if (argument < 0)
            {
                return false;
            }

            arguments[argument] = tuple;
            if (ReadEntryCall(call with { Arguments = arguments }, parameters, allowConstructedArgument: true) is not
                { Module: not null, ConstructedArgument: { IsTuple: true } prepared } producer
                || producer.Module == ErlangModuleNames.Module || prepared.Register != argument)
            {
                return false;
            }

            // The original tuple binding is outside the protected effect and
            // none of its inputs are overwritten before the outgoing copy.
            int live = Math.Max(EntryCallLiveCount(producer, parameters),
                prepared.Operands.Max(operand => operand.Source.GetValueOrDefault(-1)) + 1);
            int handler = Label();
            EmitFrameAllocation(live, 1, prepared.HeapWords);
            EmitEntryConstruction(prepared);
            EnterCatch(0, handler);
            EmitEntryCall(producer with { ConstructedArgument = null });
            EndCatch(0, handler);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitProtectedCallTuple(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Try
                    {
                        After: null,
                        Body: var body,
                        Clauses.Count: 0,
                        Catches:
                            [
                            {
                                Guard: null,
                                Patterns:
                                    [
                                        Pattern.Tuple
                                    {
                                        Items:
                                            [
                                                Pattern.Literal { Value: Atom kind },
                                                var reasonPattern,
                                                Pattern.Variable { Name: VariableScopeNames.Wildcard }
                                            ]
                                    }
                                    ],
                                Body: var fallback
                            }
                            ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause)
                || kind.Name is not (ErlangExceptionClasses.Error or ErlangExceptionClasses.Throw or ErlangExceptionClasses.Exit)
                || !AttributeLiteral.TryNormalizeConstant(fallback, out Term constant))
            {
                return false;
            }

            while (body is Expr.Block block)
            {
                body = block.Body;
            }

            if (body is Expr.Call consumer && reasonPattern is Pattern.Tuple reasonTuple
                && HasTupleTag(reasonTuple, out Atom reasonTag)
                && reasonTuple.Items.Skip(1).All(item => item is Pattern.Variable { Name: VariableScopeNames.Wildcard }))
            {
                return TryEmitPreparedTryCall(
                    clause,
                    consumer,
                    kind,
                    reasonTag,
                    reasonTuple.Items.Count,
                    constant
                );
            }

            if (reasonPattern is not Pattern.Literal { Value: Atom reason }
                || body is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Call call] })
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (ReadEntryCall(call, parameters) is not { Module: not null } producer
                || producer.Module == ErlangModuleNames.Module)
            {
                return false;
            }

            // The call consumes the incoming operands before the try succeeds.
            // Keep the landingpad operands in X and construct the success tuple after releasing the tag.
            int handler = Label();
            EmitFrameAllocation(EntryCallLiveCount(producer, parameters), 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitEntryCall(producer);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            EmitConstantCatchLanding(
                handler,
                kind,
                constant,
                unmatched =>
                {
                    owner.Op(ExactEqualTest, LabelTag, unmatched);
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(reason);
                }
            );

            return true;
        }

        private bool TryEmitPreparedTryCall(
            Clause clause,
            Expr.Call call,
            Atom kind,
            Atom reasonTag,
            int reasonArity,
            Term fallback
        )
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || clause.Patterns.Count >= FirstReservedXRegister || call.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(call, out string? module)
                || module is null or ErlangModuleNames.Module)
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>()
                .Select((variable, register) => (variable.Name, Register: register))
                .Where(input => input.Name != VariableScopeNames.Wildcard)
                .ToDictionary(input => input.Name, input => input.Register, StringComparer.Ordinal);
            if (ReadCallArgumentConstructions(
                call.Arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: inputs,
                isSelf: IsReceiverSelf
            ) is not { Loads.Count: 0, Moves.Count: 0 } plan)
            {
                return false;
            }

            // beam_ssa_opt:shrink_try hoists the non-throwing prefix. The
            // constructors and resolved self/0 cannot throw. The actual call
            // remains protected, with its source line and final argument moves.
            int handler = Label();
            EmitFrameAllocation(plan.Live, 1, plan.Constructions.Sum(item => item.HeapWords));
            EmitCallArgumentConstructions(
                plan,
                -1,
                heapChecked: true,
                afterConstruction: () =>
                {
                    owner.Op(TryEnter, YRegisterTag, 0);
                    owner.Operand(LabelTag, handler);
                }
            );
            MarkPlannedMapDefault(call, module);
            owner.EmitCallLine(call, location);
            Call(module, call.Function, call.Arguments.Count);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitConstantCatchLanding(
                handler,
                kind,
                fallback,
                unmatched => EmitDetailRecordTest(
                    1,
                    reasonArity,
                    reasonTag,
                    unmatched
                )
            );

            return true;
        }

        private void EmitConstantCatchLanding(
            int handler,
            Atom kind,
            Term constant,
            Action<int> testReason
        )
        {
            // beam_ssa_codegen:cg_try leaves class, reason and raw trace in
            // X0..X2 when neither test nor the constant fallback needs a call.
            int unmatched = Label();
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            testReason(unmatched);
            owner.EmitConstant(constant, 0);
            owner.EmitFrameReturn(1);

            Mark(unmatched);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
        }
    }
}
