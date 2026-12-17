using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedEffect(
            Term Key,
            Atom Absent,
            Term Default,
            Expr.Call Compare,
            Term Threshold,
            Atom Skip,
            Expr.Call Action,
            Term Category,
            Term Context,
            SortedDictionary<Atom, Term?> Fields,
            List<(Term Key, bool IsTrace)> Details,
            Expr.Call? Inspect,
            Term Result
        );

        // The result of the first expression is dead, but both calls and the
        // exceptional edges are observable. Only float pure pair construction
        // across a query. In particular the query must stay after the comparison.
        private ProtectedEffect? ReadProtectedEffect(
            Expr body,
            string reason,
            string? trace,
            IEnumerable<string> bound
        )
        {
            if (body is not Expr.Sequence { Items: [Expr.Block { Body: Expr.Sequence block }, var result] }
                || block.Items is not [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable setting,
                    Value: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }], Body: var fallback },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable held], Body: Expr.Variable same }]
                    }
                },
                    Expr.Case
                {
                    Value: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable level, var threshold] } compare,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom skip }], Body: Expr.Literal },
                    {
                        Guard: null, Patterns: [var other],
                        Body: Expr.Call
                        {
                            DynamicRemote: false, Arguments: [
                                        var category, Expr.Variable actual, Expr.Map { Base: null } map, var context]
                        } action
                    }]
                }]
                || !IsWildcard(other) || !DistinctBindings(setting, held)
                || bound.Contains(setting.Name) || bound.Contains(held.Name)
                || held.Name != same.Name || setting.Name != level.Name || actual.Name != setting.Name
                || ReadLiteralDictionaryKey(read) is not { } key || !TryFoldSourceConstant(fallback, out var initial)
                || !TryFoldSourceConstant(threshold, out var limit) || !TryFoldSourceConstant(category, out var kind)
                || !TryFoldSourceConstant(context, out var metadata)
                || !TryFoldSourceConstant(result is Expr.RecordConstruction record ? RecordExpressions.Create(record) : result, out var value))
            {
                return null;
            }

            var fields = new SortedDictionary<Atom, Term?>(MapKeyOrder);
            var details = new List<(Term Key, bool IsTrace)>();
            Expr.Call? inspect = null;
            foreach (var field in map.Fields)
            {
                if (field.Exact || field.Key is not Expr.Literal { Value: Atom name } || fields.ContainsKey(name))
                {
                    return null;
                }

                if (TryFoldSourceConstant(field.Value, out var literal))
                {
                    fields.Add(name, literal);
                    continue;
                }

                if (details.Count != 0 || field.Value is not Expr.List { Tail: null, Items.Count: > 0 } list)
                {
                    return null;
                }

                fields.Add(name, null);
                foreach (var item in list.Items)
                {
                    if (item is not Expr.Tuple { Items: [var label, var payload] } || !TryFoldSourceConstant(label, out var tag))
                    {
                        return null;
                    }

                    if (payload is Expr.Variable variable && (variable.Name == reason || variable.Name == trace))
                    {
                        details.Add((tag, variable.Name == trace));
                    }
                    else if (trace is null && inspect is null && payload is Expr.Call
                    {
                        Function: AutoImportNames.ProcessInfo,
                        Arguments: [Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, Expr.Literal]
                    } query && owner.ResolvesErlangBif(query) && owner.ResolvesErlangBif(self))
                    {
                        inspect = query;
                        details.Add((tag, true));
                    }
                    else
                    {
                        return null;
                    }
                }
            }

            if (!details.Any(item => !item.IsTrace) || !details.Any(item => item.IsTrace)
                || inspect is not null && !details[^1].IsTrace)
            {
                return null;
            }

            return new(
                key,
                absent,
                initial,
                compare,
                limit,
                skip,
                action,
                kind,
                metadata,
                fields,
                details,
                inspect,
                value
            );
        }

        private void EmitProtectedEffect(
            ProtectedEffect effect,
            int reason,
            BeamSourceLocation previous,
            (int Present, int Ready, int Skip) labels
        )
        {
            bool caught = effect.Inspect is null;
            int trace = reason - 1;
            int setting = caught ? trace - 1 : trace;
            var (present, ready, skip) = labels;
            EmitLiteralDictionaryRead(effect.Key, 0);
            owner.EmitAtomTest(0, effect.Absent.Name, present);
            owner.EmitConstant(effect.Default, setting, YRegisterTag);
            owner.Op(Jump, LabelTag, ready);
            Mark(present);
            SaveOutgoingX(0, setting);
            Mark(ready);
            owner.EmitConstant(effect.Threshold, 1);
            ReloadOutgoingY(setting, 0);
            var at = EmitBranchCall(effect.Compare, previous);
            owner.Op(ExactNotEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(effect.Skip);
            if (effect.Inspect is { } inspect)
            {
                EmitReceiverSelf(0);
                owner.EmitConstant(inspect.Arguments[1], 1);
                at = EmitBranchCall(inspect, at);
            }

            const int pairAndConsWords = 3 + 2;
            EmitOwnedRecordHeap(pairAndConsWords * effect.Details.Count, caught ? 0 : 1);
            const int list = 0;
            for (int index = effect.Details.Count - 1; index >= 0; index--)
            {
                var (key, isTrace) = effect.Details[index];
                bool first = index == effect.Details.Count - 1;
                int pair = first ? 0 : 1;
                owner.EmitTupleHeader(XRegisterTag, 2, pair);
                owner.LiteralOperand(key);
                if (isTrace && !caught)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, isTrace ? trace : reason);
                }

                EmitFormatCons(
                    XRegisterTag,
                    pair,
                    first ? null : XRegisterTag,
                    list,
                    list
                );
            }

            EmitMapInstruction(
                false,
                0,
                null,
                list + 1,
                effect.Fields.Count,
                2
            );
            foreach (var (name, value) in effect.Fields)
            {
                owner.LiteralOperand(name);
                if (value is null)
                {
                    owner.Operand(XRegisterTag, list);
                }
                else
                {
                    owner.LiteralOperand(value);
                }
            }

            ReloadOutgoingY(setting, 1);
            owner.EmitConstant(effect.Context, 3);
            owner.EmitSlotKills(Enumerable.Range(setting, reason - setting + 1).ToArray());
            owner.EmitConstant(effect.Category, 0);
            EmitBranchCall(effect.Action, at);
            Mark(skip);
            owner.EmitConstant(effect.Result, 0);
        }

        // The catch needs only the exception registers. Allocate Y slots for
        // values whose live intervals actually cross a call. A value consumed
        // only by the next call stays in X0 even when it has a source binding.
        private bool TryEmitProtectedEffects(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: var parameters,
                    Body: Expr.Try
                    {
                        After: null, Clauses: [], Body: Expr.Sequence { Items: [.., Expr.Case decision] } sequence,
                        Catches: [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [var kind, Pattern.Variable error, Pattern.Variable trace] }],
                                Body: var handler
                            }]
                    }
                }]
                || !IsWildcard(kind) || decision.Value is not Expr.Call { DynamicRemote: false } invoke
                || decision.Clauses is not [
                {
                    Patterns: [Pattern.Variable match],
                    Guard: Expr.Call { Function: AutoImportNames.IsBinary, Arguments: [Expr.Variable tested] } check,
                    Body: Expr.Variable returned
                },
                { Guard: null, Patterns: [Pattern.Variable reason], Body: var failure }]
                || !owner.ResolvesErlangBif(check) || match.Name != returned.Name || match.Name != tested.Name
                || parameters.Any(input => input is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var inputs = parameters.Cast<Pattern.Variable>().ToArray();
            var variables = inputs.ToList();
            var calls = new List<Expr.Call>();
            foreach (var expression in sequence.Items.SkipLast(1))
            {
                if (expression is not Expr.Match
                    {
                        Pattern: Pattern.Variable binding, Value: Expr.Call { DynamicRemote: false } call
                    })
                {
                    return false;
                }

                variables.Add(binding);
                calls.Add(call);
            }

            calls.Add(invoke);
            if (!DistinctBindings([.. variables, error, trace, reason, match]))
            {
                return false;
            }

            var names = variables.Select(variable => variable.Name).ToArray();
            if (ReadProtectedEffect(
                failure,
                reason.Name,
                null,
                names.Append(reason.Name)
            ) is not { } rejected
                || ReadProtectedEffect(
                    handler,
                    error.Name,
                    trace.Name,
                    names.Append(error.Name).Append(trace.Name)
                ) is not { } caught)
            {
                return false;
            }

            var last = Enumerable.Repeat(-1, names.Length).ToArray();
            var uses = new List<int[]>();
            int arity = inputs.Length;
            for (int step = 0; step < calls.Count; step++)
            {
                var args = new List<int>();
                foreach (var argument in calls[step].Arguments)
                {
                    int index = argument is Expr.Variable source ? Array.IndexOf(names, source.Name) : -1;
                    if (index < 0 || index >= arity + step)
                    {
                        return false;
                    }

                    last[index] = step;
                    args.Add(index);
                }

                uses.Add(args.ToArray());
            }

            // Reserve the try tag first. Reuse a retired slot only after
            // reading the last outgoing argument that refers to it.
            var slots = Enumerable.Repeat(-1, last.Length).ToArray();
            int width = 0;
            for (int index = 0; index < slots.Length; index++)
            {
                int start = index - arity;
                if (last[index] <= Math.Max(0, start + 1))
                {
                    continue;
                }

                int slot = 0;
                while (Enumerable.Range(0, index).Any(i => slots[i] == slot && last[i] > start))
                {
                    slot++;
                }

                slots[index] = slot;
                width = Math.Max(width, slot + 1);
            }

            // Two distinct live values are needed on the ordinary failure
            // edge. The handler can also reuse the retired try tag.
            width = Math.Max(2, width);
            int frame = width + 1;
            int tag = width;

            int Slot(int index) => width - 1 - slots[index];

            int reject = Label();
            var normalLabels = (Label(), Label(), Label());
            int done = Label();
            int recover = Label();
            EmitFrameAllocation(arity, frame);
            int unbound = width - slots.Take(arity).Count(slot => slot >= 0);
            if (unbound > 0)
            {
                EmitFrameInitialization(0, unbound);
            }

            for (int i = arity - 1; i >= 0; i--)
            {
                if (slots[i] >= 0)
                {
                    SaveOutgoingX(i, Slot(i));
                }
            }

            owner.Op(TryEnter, YRegisterTag, tag);
            owner.Operand(LabelTag, recover);
            var at = location;
            for (int step = 0; step < calls.Count; step++)
            {
                var registers = new List<(int Destination, int Source)>();
                var stack = new List<(int Destination, int Source)>();
                for (int destination = 0; destination < uses[step].Length; destination++)
                {
                    int source = uses[step][destination];
                    if (step > 0 && source != arity + step - 1)
                    {
                        stack.Add((destination, Slot(source)));
                    }
                    else
                    {
                        int register = step == 0 ? source : 0;
                        if (register != destination)
                        {
                            registers.Add((destination, register));
                        }
                    }
                }

                int[] expired = uses[step].Distinct().Where(i => slots[i] >= 0 && last[i] == step).Select(Slot).Order().ToArray();
                owner.EmitOrderedTailMoves(
                    registers,
                    [],
                    stack,
                    expired
                );
                at = EmitBranchCall(calls[step], at);
                if (step + 1 < calls.Count && slots[arity + step] >= 0)
                {
                    SaveOutgoingX(0, Slot(arity + step));
                }
            }

            SaveOutgoingX(0, tag - 1);
            owner.Op(IsBinary, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(tag - 1, 0);
            owner.Op(Jump, LabelTag, done);
            Mark(reject);
            EmitProtectedEffect(
                rejected,
                tag - 1,
                at,
                normalLabels
            );
            Mark(done);
            owner.Op(TryEnd, YRegisterTag, tag);
            owner.EmitFrameReturn(frame);

            Mark(recover);
            owner.Op(TryCase, YRegisterTag, tag);
            SaveOutgoingX(1, tag);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            SaveOutgoingX(0, tag - 1);
            EmitProtectedEffect(
                caught,
                tag,
                location,
                (Label(), Label(), Label())
            );
            owner.EmitFrameReturn(frame);

            return true;
        }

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
