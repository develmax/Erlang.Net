using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (Expr.Tuple Tuple, Expr.RecordUpdate Update, Expr.Call Call)? ReadEntryRecordCall(Expr body)
        {
            Pattern.Variable? result = null;
            Expr.Call? call = null;
            if (body is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding, Value: Expr.Call producer },
                        Expr.Tuple returned
                    ]
                })
            {
                result = binding;
                call = producer;
                body = returned;
            }

            if (body is not Expr.Tuple { Items.Count: >= 2 } tuple || tuple.Items[^1] is not Expr.RecordUpdate
                { Value: Expr.Variable, Fields: [var field] } update)
            {
                return null;
            }

            if (result is null && field.Value is Expr.Call inline)
            {
                return (tuple, update, inline);
            }

            return result is not null && field.Value is Expr.Variable replacement && result.Name == replacement.Name
                ? (tuple, update, call!)
                : null;
        }

        private Action? ReadEntryRecordUpdate(
            Expr body,
            IReadOnlyList<Pattern> patterns,
            IEnumerable<(string Name, int Input, int Field)> projected
        )
        {
            if (ReadEntryRecordCall(body) is not { } entry
                || entry.Update.Value is not Expr.Variable state
                || body is Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Variable resultBinding }, _] }
                    && patterns.SelectMany(Semantics.Variables).Contains(resultBinding.Name, StringComparer.Ordinal)
                || !TryResolveOrdinaryCallTarget(entry.Call, out string? module))
            {
                return null;
            }

            var (returned, update, call) = entry;
            int fieldIndex = update.Fields[0].Index;

            int source = -1;
            for (int index = 0; index < patterns.Count; index++)
            {
                if (patterns[index] is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var shape)
                    && binding.Name == state.Name && shape is Pattern.Tuple tuple && tuple.Items.Count == update.Arity
                    && HasTupleTag(tuple, out Atom tag) && tag.Name == update.Name)
                {
                    source = index;
                    break;
                }
            }

            if (source < 0)
            {
                return null;
            }

            var prefix = new Term[returned.Items.Count - 1];
            for (int index = 0; index < prefix.Length; index++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(returned.Items[index], out prefix[index]))
                {
                    return null;
                }
            }

            var fields = projected.ToDictionary(field => field.Name, field => (field.Input, field.Field), StringComparer.Ordinal);
            for (int index = 0; index < patterns.Count; index++)
            {
                if (patterns[index] is Pattern.Variable { Name: not VariableScopeNames.Wildcard } input)
                {
                    fields.TryAdd(input.Name, (index, -1));
                }
            }

            return PlanCheckedRecordCallUpdate(
                update.Arity,
                fieldIndex,
                source,
                call,
                module,
                fields,
                prefix
            );
        }

        private Action? ReadCheckedEntryRecordCallUpdate(
            Clause clause,
            Dictionary<string, (int Input, int? Field)> bindings
        )
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || clause.Guard is not null
                || clause.Body is not Expr.RecordUpdate
                {
                    Value: Expr.Variable source, Fields: [{ Value: Expr.Call call, Index: var field }]
                } update
                || !bindings.TryGetValue(source.Name, out var carrier) || carrier.Field is not null
                || carrier.Input >= clause.Patterns.Count || clause.Patterns[carrier.Input] is not AliasPattern alias
                || !TryReadPatternAlias(alias, out var variable, out var shape) || variable.Name != source.Name
                || shape is not Pattern.Tuple tuple || tuple.Items.Count != update.Arity
                || !HasTupleTag(tuple, out Atom tag) || tag.Name != update.Name
                || !TryResolveOrdinaryCallTarget(call, out string? module))
            {
                return null;
            }

            var fields = bindings.ToDictionary(
                binding => binding.Key,
                binding => (binding.Value.Input, binding.Value.Field ?? -1),
                StringComparer.Ordinal
            );

            return PlanCheckedRecordCallUpdate(
                update.Arity,
                field,
                carrier.Input,
                call,
                module,
                fields,
                []
            );
        }

        // Split a first-argument type test before the allocation. Each
        // arm of orelse owns a separate frame and its own exception sites.
        // The true edges can share a return, but the false edges keep
        // different live arguments for their nested tail calls.
        private bool TryEmitRecordDisjunction(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Pattern.Variable key, Pattern.Variable state],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Call { Arguments: [Expr.Variable firstKey, Expr.RecordAccess left] } first,
                        Right: Expr.Call { Arguments: [Expr.Call map, Expr.Variable saved] } pass
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable value, Pattern.Variable other],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Call { Arguments: [Expr.Call prepare, Expr.RecordAccess right] } second,
                        Right: Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.RecordAccess extra] } convert, Expr.Variable kept] } tail
                    }
                }]
                || !DistinctBindings(key, state) || !DistinctBindings(value, other)
                || !IsDirectStateBif(guard, AutoImportNames.IsAtom, key.Name)
                || firstKey.Name != key.Name || !MatchesVariables(map.Arguments, key)
                || !MatchesVariables(prepare.Arguments, value) || saved.Name != state.Name || kept.Name != value.Name
                || left.Value is not Expr.Variable a || a.Name != state.Name
                || right.Value is not Expr.Variable b || b.Name != other.Name
                || extra.Value is not Expr.Variable c || c.Name != other.Name
                || right.Name != extra.Name || right.Arity != extra.Arity
                || !TryResolveOrdinaryCallTarget(first, out var firstModule)
                || !TryResolveOrdinaryCallTarget(second, out var secondModule)
                || !TryResolveOrdinaryCallTarget(map, out var mapModule)
                || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(pass, out var passModule)
                || !TryResolveOrdinaryCallTarget(tail, out var tailModule))
            {
                return false;
            }

            bool firstBoolean = owner.HasBooleanCallResult(first, firstModule is null);
            bool secondBoolean = owner.HasBooleanCallResult(second, secondModule is null);
            int negative = firstBoolean ? 0 : Label();
            int invalidFirst = firstBoolean ? 0 : Label();
            int alternative = Label();
            int success = Label();
            int reject = Label();
            int invalidSecond = secondBoolean ? 0 : Label();
            int badInput = Label();
            int badProjection = Label();

            owner.Op(IsAtom, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                badInput,
                XRegisterTag,
                1,
                Term.A(left.Name),
                left.Arity
            );
            SaveInputs();
            owner.EmitTuplePart(1, left.Index, 1);
            var tested = EmitBranchCall(first, location);
            if (firstBoolean)
            {
                owner.Op(ExactNotEqualTest, LabelTag, success);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            }
            else
            {
                Select(negative, invalidFirst);
                Mark(negative);
            }

            ReloadOutgoingY(1, 0);
            bool relocate = mapModule is null || !BeamTrimBifs.IsPure(mapModule, map.Function, 1);
            if (relocate)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
            }
            else
            {
                owner.EmitSlotKills([1]);
            }
            var mapped = EmitBranchCall(map, tested);
            ReloadOutgoingY(0, 1);
            if (passModule is not null)
            {
                owner.EmitCallLine(pass, mapped);
            }
            EmitTerminalCallTail(
                pass,
                passModule,
                true,
                relocate ? 1 : 2
            );
            EmitInvalid(invalidFirst, tested);

            Mark(alternative);
            SaveInputs();
            var before = EmitBranchCall(prepare, location);
            owner.EmitRecordTest(
                badProjection,
                YRegisterTag,
                0,
                Term.A(right.Name),
                right.Arity
            );
            EmitSavedRecordField(0, right.Index, 1);
            var checkedAt = EmitBranchCall(second, before);
            if (secondBoolean)
            {
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
            }
            else
            {
                Select(reject, invalidSecond);
            }
            Mark(success);
            owner.EmitFrameReturn(2);
            Mark(reject);
            EmitSavedRecordField(0, extra.Index, 0);
            EmitRangeTrim(1, 1);
            var converted = EmitBranchCall(convert, checkedAt);
            ReloadOutgoingY(0, 1);
            if (tailModule is not null)
            {
                owner.EmitCallLine(tail, converted);
            }
            EmitTerminalCallTail(
                tail,
                tailModule,
                true,
                1
            );
            EmitInvalid(invalidSecond, checkedAt);
            EmitProjectionRecordError(left, 1, badInput);
            Mark(badProjection);
            EmitSavedRecordFailure(right, 0);

            return true;

            void SaveInputs()
            {
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
            }

            void Select(int no, int error)
            {
                owner.EmitAtomSelection(
                    0,
                    error,
                    ErlangBooleanAtoms.False,
                    no,
                    ErlangBooleanAtoms.True,
                    success
                );
            }

            void EmitInvalid(int label, BeamSourceLocation at)
            {
                if (label == 0)
                {
                    return;
                }
                Mark(label);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitProtectedPair(AtomTag, owner.Intern(ErlangErrorReasons.BadArgument));
                owner.EmitLine(at);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 2);
            }
        }

        // The send precedes the first record access. Retain both records
        // until their own checks and last reads, independently of each other.
        private bool TryEmitSentRecordProjections(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable peer, Pattern.Variable key, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable to,
                            Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable sent] }
                        } send,
                    Expr.Match
                        {
                            Pattern: Pattern.Variable result,
                            Value: Expr.Call { Arguments: [Expr.Literal option, Expr.RecordAccess read, Expr.Literal fallback] } inspect
                        },
                    Expr.Call effect,
                    Expr.RecordUpdate
                        {
                            Value: Expr.Variable saved, Fields: [
                            { Value: Expr.Call { Arguments: [Expr.Variable k, Expr.Variable p, Expr.RecordAccess current] } store } field]
                        } update]
                    }
                }] || !DistinctBindings(
                    input,
                    peer,
                    key,
                    state,
                    result
                )
                || to.Name != peer.Name || sent.Name != key.Name
                || read.Value is not Expr.Variable first || first.Name != input.Name
                || saved.Name != state.Name || k.Name != key.Name || p.Name != peer.Name
                || current.Value is not Expr.Variable second || second.Name != state.Name
                || current.Name != update.Name || current.Arity != update.Arity
                || !TryResolveOrdinaryCallTarget(inspect, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(store, out _) || effect.Arguments.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var projections = new SortedDictionary<int, int>();
            int liveResult = -1;
            int liveKey = -1;
            for (int index = 0; index < effect.Arguments.Count; index++)
            {
                switch (effect.Arguments[index])
                {
                    case Expr.RecordAccess { Value: Expr.Variable source } projection
                        when source.Name == input.Name && projection.Name == read.Name && projection.Arity == read.Arity
                        && projections.TryAdd(projection.Index, index):
                        break;
                    case Expr.Variable variable when variable.Name == result.Name && liveResult < 0:
                        liveResult = index;
                        break;
                    case Expr.Variable variable when variable.Name == key.Name && liveKey < 0:
                        liveKey = index;
                        break;
                    default:
                        return false;
                }
            }

            if (liveResult <= 0 || liveKey <= 0)
            {
                return false;
            }

            int invalidState = Label();
            int invalidInput = Label();
            EmitFrameAllocation(function.Arity, function.Arity, 3);
            for (int slot = 0; slot < function.Arity; slot++)
            {
                SaveOutgoingX(function.Arity - slot - 1, slot);
            }
            EmitMessagePair(tag, XRegisterTag, 2);
            ReloadOutgoingY(2, 0);
            EmitMessageSource(send, location);

            owner.EmitRecordTest(
                invalidInput,
                YRegisterTag,
                3,
                Term.A(read.Name),
                read.Arity
            );
            EmitSavedRecordField(3, read.Index, 1);
            owner.EmitConstant(fallback.Value, 2);
            owner.EmitConstant(option.Value, 0);
            var inspected = EmitBranchCall(inspect, owner.lastEmittedLine);
            foreach (var (index, register) in projections)
            {
                EmitSavedRecordField(3, index, register == 0 ? liveResult : register);
            }
            ReloadOutgoingY(1, liveKey);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, liveResult);
            owner.EmitSlotKills([3]);
            var applied = EmitBranchCall(effect, inspected);

            owner.EmitRecordTest(
                invalidState,
                YRegisterTag,
                0,
                Term.A(current.Name),
                current.Arity
            );
            EmitSavedRecordField(0, current.Index, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(store, applied);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitSavedRecordUpdate(update.Arity, field.Index);
            owner.EmitFrameReturn(1);

            Mark(invalidState);
            EmitSavedRecordFailure(current, 0);
            Mark(invalidInput);
            EmitSavedRecordFailure(read, 3);

            return true;
        }

        // A variant column can be selected before opening any branch
        // frame. Only project the common payload before a multi-tag switch.
        // Delay all writes until every row has a plan and the fallback can
        // still consume the unmodified selector.
        private bool TryEmitVariantContinuations(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Arity != 3 || function.Clauses.Count < 4
                || function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Pattern.Variable dest, Pattern.Variable selector, Pattern.Variable initial],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Arguments: [Expr.Variable address, Expr.Tuple
                            {
                                Items: [Expr.Literal outer,
                            Expr.Tuple { Items: [Expr.Literal inner, Expr.Variable original] }]
                            }]
                        } reply,
                        Expr.Call last]
                    }
                }
                || !DistinctBindings(dest, selector, initial) || dest.Name != address.Name || selector.Name != original.Name
                || !MatchesVariables(last.Arguments, initial) || !HasOrdinaryClosedTryTarget(reply) || !HasOrdinaryClosedTryTarget(last))
            {
                return false;
            }

            var rows = new Dictionary<(int Width, Atom Tag), Func<bool, Action>>();
            var errors = new List<Action<int>>();
            var cold = new List<int>();
            Func<Action>? atom = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Pattern.Variable peer, var pattern, Pattern.Variable state],
                        Body: Expr.Sequence sequence
                    } || !DistinctBindings(peer, state))
                {
                    return false;
                }

                if (pattern is Pattern.Literal { Value: Atom literal })
                {
                    if (atom is not null || PlanProtectedVariant(
                        sequence,
                        peer,
                        state,
                        literal,
                        errors,
                        cold
                    ) is not { } plan)
                    {
                        return false;
                    }

                    atom = plan;
                    continue;
                }

                if (pattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable payload, ..] } tuple
                    || !DistinctBindings(peer, payload, state)
                    || tuple.Items.Skip(2).Any(item => !IsWildcard(item)
                        && !(item is Pattern.Variable unused && DistinctBindings(
                            peer,
                            payload,
                            state,
                            unused
                        )
                            && !LocalFunctionEntries.Walk(sequence).OfType<Expr.Variable>().Any(use => use.Name == unused.Name)))
                    || tuple.Items.Skip(2).OfType<Pattern.Variable>().Where(v => !IsWildcard(v))
                        .GroupBy(v => v.Name).Any(group => group.Count() != 1))
                {
                    return false;
                }

                var emit = PlanVariantEffect(
                    sequence,
                    peer,
                    state,
                    payload
                )
                    ?? PlanVariantChoice(
                        sequence,
                        peer,
                        state,
                        payload,
                        errors,
                        cold
                    );
                if (emit is null || !rows.TryAdd((tuple.Items.Count, tag), emit))
                {
                    return false;
                }
            }

            if (atom is null || rows.Keys.Select(k => k.Width).Distinct().Count() < 2)
            {
                return false;
            }

            var tables = rows.GroupBy(row => row.Key.Width).OrderByDescending(group => group.Key).Select(group =>
            {
                int entry = Label();
                bool shared = group.Count() > 1;
                var arms = group.OrderByDescending(row => row.Key.Tag, AtomDispatchOrder)
                    .Select(row => (row.Key.Tag, Target: shared ? Label() : entry, Emit: row.Value(shared))).ToArray();

                return (Width: group.Key, Entry: entry, Arms: arms);
            }).ToArray();
            int scalar = Label();
            var emitAtom = atom();
            int fallback = Label();
            cold.Add(fallback);
            foreach (var _ in errors)
            {
                cold.Add(Label());
            }

            owner.EmitTupleArityDispatch(
                fallback,
                tables.Reverse().Select(t => (t.Width, t.Entry)).ToArray(),
                register: 1,
                typeFailure: scalar
            );
            foreach (var table in tables)
            {
                Mark(table.Entry);
                owner.EmitTuplePart(1, 0, 3);
                if (table.Arms.Length == 1)
                {
                    owner.EmitAtomTest(3, table.Arms[0].Tag.Name, fallback);
                    table.Arms[0].Emit();
                    continue;
                }

                owner.EmitTuplePart(1, 1, 4);
                EmitAtomMatrixSelection(3, fallback, table.Arms.Reverse().Select(arm => (arm.Tag, arm.Target)));
                foreach (var arm in table.Arms)
                {
                    Mark(arm.Target);
                    arm.Emit();
                }
            }

            Mark(scalar);
            emitAtom();
            Mark(fallback);
            EmitFrameAllocation(3, 1, 6);
            SaveOutgoingX(2, 0);
            foreach (var tag in new[] { inner, outer })
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 1);
            }
            EmitReplyContinuation(reply, last, location);
            for (int i = 0; i < errors.Count; i++)
            {
                errors[i](cold[i + 1]);
            }

            return true;
        }

        private void EmitReplyContinuation(Expr.Call reply, Expr.Call last, BeamSourceLocation previous)
        {
            EmitBranchCall(reply, previous);
            ReloadOutgoingY(0, 0);
            EmitTerminalCallTail(
                last,
                null,
                true,
                1
            );
        }

        private Func<bool, Action>? PlanVariantEffect(
            Expr.Sequence sequence,
            Pattern.Variable peer,
            Pattern.Variable state,
            Pattern.Variable payload
        )
        {
            if (sequence.Items is not [
                Expr.Match { Pattern: Pattern.Variable next, Value: Expr.Call effect },
                Expr.Call { Arguments: [Expr.Variable recipient, Expr.Literal constant] } reply,
                Expr.Call last]
                || !DistinctBindings(
                    peer,
                    state,
                    payload,
                    next
                ) || recipient.Name != peer.Name
                || !MatchesVariables(effect.Arguments, payload, state) || !MatchesVariables(last.Arguments, next)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !HasOrdinaryClosedTryTarget(reply) || !HasOrdinaryClosedTryTarget(last))
            {
                return null;
            }

            return shared => () =>
            {
                EmitFrameAllocation(shared ? 5 : 3, 1);
                SaveOutgoingX(0, 0);
                if (!shared)
                {
                    owner.EmitTuplePart(1, 1, 0);
                }
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                if (shared)
                {
                    owner.MoveToX0(XRegisterTag, 4);
                }
                var at = EmitBranchCall(effect, location);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(constant.Value, 1);
                EmitReplyContinuation(reply, last, at);
            };
        }

        private Func<bool, Action>? PlanVariantChoice(
            Expr.Sequence sequence,
            Pattern.Variable peer,
            Pattern.Variable state,
            Pattern.Variable payload,
            List<Action<int>> errors,
            List<int> cold
        )
        {
            if (sequence.Items is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable token, Value: Expr.Call
                    { Function: AutoImportNames.MakeRef, Arguments: [], DynamicRemote: false } create
                },
                Expr.Match
                {
                    Pattern: Pattern.Variable next, Value: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal option, Expr.RecordAccess { Value: Expr.Variable input } access] } test,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Call yes },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Call no }]
                    }
                },
                Expr.Call { Arguments: [Expr.Variable recipient, Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] }] } reply,
                Expr.Call last]
                || !DistinctBindings(
                    peer,
                    state,
                    payload,
                    token,
                    next
                ) || input.Name != payload.Name || token.Name != result.Name
                || recipient.Name != peer.Name || !owner.ResolvesErlangBif(create) || !TryResolveOrdinaryCallTarget(test, out _)
                || !MatchesVariables(
                    yes.Arguments,
                    payload,
                    peer,
                    token,
                    state
                ) || !MatchesVariables(
                    no.Arguments,
                    payload,
                    peer,
                    token,
                    state
                )
                || !MatchesVariables(last.Arguments, next) || !HasOrdinaryClosedTryTarget(yes) || !HasOrdinaryClosedTryTarget(no)
                || !HasOrdinaryClosedTryTarget(reply) || !HasOrdinaryClosedTryTarget(last))
            {
                return null;
            }

            return shared =>
            {
                int positive = Label();
                int negative = Label();
                int join = Label();
                var at = CallLocation(test, location);
                int unexpected = errors.Count + 1;
                errors.Add(label => EmitBooleanCaseFailure(label, at));
                int bad = errors.Count + 1;
                errors.Add(label =>
                {
                    Mark(label);
                    EmitSavedRecordFailure(access, 1);
                });

                return () =>
                {
                    EmitFrameAllocation(shared ? 5 : 3, 4);
                    owner.EmitSlotKills([0]);
                    if (!shared)
                    {
                        owner.EmitTuplePart(1, 1, 4);
                    }
                    SaveOutgoingX(4, 1);
                    SaveOutgoingX(2, 2);
                    SaveOutgoingX(0, 3);
                    Call(create.Module, create.Function, 0);
                    SaveOutgoingX(0, 0);
                    owner.EmitRecordTest(
                        cold[bad],
                        YRegisterTag,
                        1,
                        Term.A(access.Name),
                        access.Arity
                    );
                    EmitSavedRecordField(1, access.Index, 1);
                    owner.EmitConstant(option.Value, 0);
                    EmitBranchCall(test, location);
                    EmitBooleanSelector(positive, negative, cold[unexpected]);
                    EmitChoice(yes);
                    JumpTo(join);
                    Mark(negative);
                    EmitChoice(no);
                    Mark(join);
                    EmitOwnedRecordHeap(3, 0);
                    EmitMessagePair(tag, YRegisterTag, 0);
                    ReloadOutgoingY(3, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        2,
                        YRegisterTag,
                        3
                    );
                    EmitRangeTrim(3, 1);
                    EmitReplyContinuation(reply, last, owner.lastEmittedLine);
                };

                void EmitChoice(Expr.Call selected)
                {
                    ReloadOutgoingY(0, 2);
                    ReloadOutgoingY(2, 3);
                    ReloadOutgoingY(3, 1);
                    ReloadOutgoingY(1, 0);
                    owner.EmitSlotKills([1, 2]);
                    EmitBranchCall(selected, at);
                    SaveOutgoingX(0, 2);
                }
            };
        }

        private Func<Action>? PlanProtectedVariant(
            Expr.Sequence sequence,
            Pattern.Variable peer,
            Pattern.Variable state,
            Atom literal,
            List<Action<int>> errors,
            List<int> cold
        )
        {
            if (sequence.Items is not [
                Expr.Call { Arguments: [Expr.Variable recipient, var value] } reply,
                Expr.Try
                {
                    After: null, Clauses.Count: 0,
                    Body: Expr.Call { DynamicRemote: false, Arguments: [Expr.RecordAccess { Value: Expr.Variable source } access] } effect,
                    Catches: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom kind },
                        Pattern.Literal { Value: Atom reason }, var stack]
                            }], Body: Expr.Literal
                        }]
                },
                Expr.Call
                {
                    Arguments: [Expr.RecordUpdate
                    {
                        Value: Expr.Variable saved,
                        Fields: [{ Value: Expr.Literal replacement } field]
                    } update]
                } last]
                || !IsWildcard(stack) || peer.Name != recipient.Name || state.Name != source.Name || state.Name != saved.Name
                || !AttributeLiteral.TryNormalizeConstant(value, out var response)
                || !HasOrdinaryClosedTryTarget(reply) || !HasOrdinaryClosedTryTarget(last)
                || !TryResolveOrdinaryCallTarget(effect, out _)
                    && !(effect.Function == AutoImportNames.Unregister && owner.ResolvesErlangBif(effect)))
            {
                return null;
            }

            return () =>
            {
                int caught = Label();
                int join = Label();
                int rethrow = Label();
                int invalidRead = errors.Count + 1;
                errors.Add(label =>
                {
                    Mark(label);
                    EmitSavedRecordFailure(access, 0);
                });
                int invalidUpdate = errors.Count + 1;
                errors.Add(label =>
                {
                    Mark(label);
                    if (update.FailureSourceLine > 0)
                    {
                        owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
                    }
                    owner.Op(BadRecord, YRegisterTag, 0);
                });

                return () =>
                {
                    owner.EmitAtomTest(1, literal.Name, cold[0]);
                    EmitFrameAllocation(3, 2);
                    owner.EmitSlotKills([1]);
                    SaveOutgoingX(2, 0);
                    owner.EmitConstant(response, 1);
                    var previous = EmitBranchCall(reply, location);
                    owner.Op(TryEnter, YRegisterTag, 1);
                    owner.Operand(LabelTag, caught);
                    owner.EmitRecordTest(
                        cold[invalidRead],
                        YRegisterTag,
                        0,
                        Term.A(access.Name),
                        access.Arity
                    );
                    EmitSavedRecordField(0, access.Index, 0);
                    EmitBranchCall(effect, previous);
                    owner.Op(TryEnd, YRegisterTag, 1);
                    JumpTo(join);
                    Mark(caught);
                    owner.Op(TryCase, YRegisterTag, 1);
                    owner.EmitAtomTest(
                        0,
                        kind.Name,
                        rethrow,
                        AtomTypeBits
                    );
                    owner.EmitAtomTest(1, reason.Name, rethrow);
                    Mark(join);
                    // A caught error does not establish the record shape
                    // on every predecessor. Check the update independently.
                    owner.EmitRecordTest(
                        cold[invalidUpdate],
                        YRegisterTag,
                        0,
                        Term.A(update.Name),
                        update.Arity
                    );
                    EmitOwnedRecordHeap(update.Arity + 1, 0);
                    EmitOwnedRecordUpdate(
                        update.Arity,
                        YRegisterTag,
                        0,
                        0,
                        [(field.Index, 0, 0, replacement.Value)]
                    );
                    EmitTerminalCallTail(
                        last,
                        null,
                        true,
                        2
                    );
                    Mark(rethrow);
                    owner.Op(Raise, XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                };
            };
        }

        // A pair whose first component is either an atom or a tagged
        // product has disjoint first-column constructors. Keep the entire
        // selector in X0 until all tests that can raise case_clause finish.
        private bool TryEmitNestedVariantRows(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: var body }]
                || IsWildcard(input))
            {
                return false;
            }

            Expr.Case decision;
            Expr.Call first;
            Pattern.Variable retained;
            Expr.RecordUpdate update;
            bool terminal;
            if (body is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Tuple { Items: [var ignored, Pattern.Variable saved] }, Value: Expr.Call initial },
                        Expr.Case choice,
                        Expr.RecordUpdate result]
                } && IsWildcard(ignored))
            {
                decision = choice;
                first = initial;
                retained = saved;
                update = result;
                terminal = false;
            }
            else if (body is Expr.Case { Value: Expr.Call read } direct
                && direct.Clauses.FirstOrDefault(c => c.Body is Expr.Call) is
                {
                    Patterns: [Pattern.Tuple { Items: [_, Pattern.Variable next] }],
                    Body: Expr.Call { Arguments: [.., Expr.RecordUpdate replacement] }
                })
            {
                decision = direct;
                first = read;
                retained = next;
                update = replacement;
                terminal = true;
            }
            else
            {
                return false;
            }

            if (decision.Clauses.Count != 2 || decision.Clauses.Any(row => row.Guard is not null)
                || decision.Value is not Expr.Call selector || !TryResolveOrdinaryCallTarget(first, out _)
                || first.Arguments is not [Expr.RecordAccess { Value: Expr.Variable source } field]
                || source.Name != input.Name || field.Name != update.Name || field.Arity != update.Arity
                || update.Value is not Expr.Variable target || target.Name != input.Name
                || update.Fields is not [{ Value: Expr.Variable value } change] || value.Name != retained.Name
                || decision.Clauses.FirstOrDefault(row => row.Body is Expr.Call) is not
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Tuple payload] }, var remainder]
                    }],
                    Body: Expr.Call invoke
                }
                || decision.Clauses.FirstOrDefault(row => row.Body is not Expr.Call) is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom fallback }, var discarded] }],
                    Body: var alternative
                }
                || !IsWildcard(discarded) || payload.Items.Count < 2 || payload.Items.Count >= FirstReservedXRegister
                || payload.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !TryResolveOrdinaryCallTarget(invoke, out var module))
            {
                return false;
            }

            var columns = payload.Items.Cast<Pattern.Variable>().ToArray();
            int width = columns.Length;
            if (!DistinctBindings([input, retained, .. columns])
                || !MatchesVariables(invoke.Arguments.Take(width).ToArray(), columns))
            {
                return false;
            }

            if (terminal)
            {
                if (invoke.Arguments.Count != width + 1 || alternative is not Expr.Variable unchanged
                    || unchanged.Name != input.Name || !ReferenceEquals(remainder, retained))
                {
                    return false;
                }

                if (!HasOnlyLocalCalls(
                    function,
                    1,
                    (_, edge) => edge.Arguments[0] switch
                    {
                        Expr.RecordConstruction record => record.Definition.Name == update.Name
                            && record.Definition.Fields.Count + 1 == update.Arity,
                        Expr.RecordUpdate producer => producer.Name == update.Name && producer.Arity == update.Arity,
                        _ => false
                    }
                ))
                {
                    return false;
                }

                // A known shape permits a direct read. Destructive updates
                // separately require a fresh producer on each emitted edge.
                owner.transferredRecordTails.Add((function.Name, function.Arity));
            }
            else if (invoke.Arguments.Count != width || !IsWildcard(remainder)
                || alternative is not Expr.Literal || !MatchesVariables(selector.Arguments, retained)
                || !TryResolveOrdinaryCallTarget(selector, out _))
            {
                return false;
            }

            int atom = Label();
            int join = terminal ? 0 : Label();
            int failure = Label();
            int mismatch = terminal ? 0 : Label();
            int invalid = terminal ? 0 : Label();
            if (!terminal)
            {
                EmitDetailRecordTest(
                    0,
                    field.Arity,
                    Term.A(field.Name),
                    invalid
                );
            }

            EmitFrameAllocation(1, terminal ? 1 : 2);
            if (!terminal)
            {
                owner.EmitSlotKills([0]);
            }
            SaveOutgoingX(0, terminal ? 0 : 1);
            owner.EmitTuplePart(0, field.Index, 0);
            var initialLocation = EmitBranchCall(first, location);
            var selectedLocation = initialLocation;
            if (!terminal)
            {
                EmitTupleArityGuard(0, 2, mismatch);
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 0);
                ReloadOutgoingY(0, 0);
                selectedLocation = EmitBranchCall(selector, initialLocation);
            }

            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 1);
            EmitDetailRecordTest(
                1,
                2,
                tag,
                failure,
                TupleTypeBits
            );
            owner.EmitTuplePart(1, 1, 1);
            EmitTupleArityGuard(1, width, failure);
            if (terminal)
            {
                EmitOwnedRecordHeap(update.Arity + 1, 2);
                owner.EmitTuplePart(0, 1, 0);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    YRegisterTag,
                    0,
                    width,
                    [(change.Index, XRegisterTag, 0, null)]
                );
            }

            // Project in index order. The second result cannot occupy X1
            // until the last read of the product, so exchange it afterwards.
            for (int i = 0; i < width; i++)
            {
                int destination = i == width - 1 ? 1 : i == 1 ? width - 1 : i;
                owner.EmitTuplePart(1, i, destination);
            }
            if (width > 2)
            {
                owner.Op(Swap, XRegisterTag, 1);
                owner.Operand(XRegisterTag, width - 1);
            }

            if (terminal)
            {
                owner.EmitCallLine(invoke, selectedLocation);
                EmitTerminalCallTail(
                    invoke,
                    module,
                    true,
                    1
                );
            }
            else
            {
                EmitBranchCall(invoke, selectedLocation);
                JumpTo(join);
            }
            Mark(atom);
            owner.EmitAtomTest(1, fallback.Name, failure);
            if (terminal)
            {
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }
            else
            {
                Mark(join);
                EmitOwnedRecordHeap(update.Arity + 1, 0);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    YRegisterTag,
                    1,
                    0,
                    [(change.Index, YRegisterTag, 0, null)]
                );
                owner.EmitFrameReturn(2);
            }

            Mark(failure);
            owner.EmitLine(selectedLocation);
            owner.Op(CaseEnd, XRegisterTag, 0);
            if (!terminal)
            {
                Mark(mismatch);
                owner.EmitLine(initialLocation);
                owner.Op(BadMatch, XRegisterTag, 0);
                EmitProjectionRecordError(field, 0, invalid);
            }

            return true;
        }

        // A lookup followed by a send needs the two original arguments
        // across the first call. Only the record crosses the second call.
        private bool TryEmitNotifiedRecordTransfer(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable lookupKey, Expr.RecordAccess read] } lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom present }, Pattern.Variable address] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Binary
                                {
                                    Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                                    Right: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable messageKey] }
                                } send,
                            Expr.Call
                                {
                                    Arguments: [Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable saved,
                                        Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable changeKey, Expr.RecordAccess again] } change } field]
                                    } update]
                                } transfer]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }], Body: Expr.Variable unchanged }]
                    }
                }] || !DistinctBindings(key, state, address) || key.Name != lookupKey.Name || key.Name != changeKey.Name
                || key.Name != messageKey.Name || state.Name != saved.Name || state.Name != unchanged.Name
                || address.Name != recipient.Name || read.Value is not Expr.Variable input || input.Name != state.Name
                || again.Value is not Expr.Variable record || record.Name != state.Name || again.Arity != read.Arity
                || again.Name != read.Name || update.Arity != read.Arity || update.Name != read.Name
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(change, out _)
                || !TryResolveOrdinaryCallTarget(transfer, out var module))
            {
                return false;
            }

            int other = Label();
            int failure = Label();
            int invalid = Label();
            EmitDetailRecordTest(
                1,
                read.Arity,
                Term.A(read.Name),
                invalid
            );
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitTuplePart(1, read.Index, 1);
            var selection = EmitBranchCall(lookup, location);
            owner.Op(IsTuple, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                present,
                failure,
                TupleTypeBits
            );
            EmitOwnedRecordHeap(3, 1);
            owner.Op(PutTuple, XRegisterTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitMessageSource(send, selection);
            EmitSavedRecordField(0, again.Index, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            var changed = EmitBranchCall(change, owner.lastEmittedLine);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitSavedRecordUpdate(update.Arity, field.Index);
            owner.EmitCallLine(transfer, changed);
            EmitTerminalCallTail(
                transfer,
                module,
                true,
                1
            );

            Mark(other);
            owner.EmitAtomTest(0, absent.Name, failure);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            Mark(failure);
            owner.EmitLine(selection);
            owner.Op(CaseEnd, XRegisterTag, 0);
            EmitProjectionRecordError(read, 1, invalid);

            return true;
        }

        // A field read common to both paths proves the record before
        // the first call. Keep the carrier at the bottom of the frame
        // until the other inputs have been consumed by the tuple.
        private bool TryEmitSharedRecordContinuation(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null } row] || row.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            Expr.Case decision;
            Expr.RecordUpdate update;
            Expr.Call selected;
            Term? literal = null;
            if (row.Body is Expr.Case
                {
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal key], Body: Expr.Call transfer },
                    { Guard: null, Patterns: [var fallback], Body: Expr.RecordUpdate change }
                    ]
                } tail && (IsWildcard(fallback) || fallback is Erlang.Pattern.Any))
            {
                decision = tail;
                selected = transfer;
                update = change;
                literal = key.Value;
            }
            else if (row.Body is Expr.Sequence { Items: [Expr.Case choice, Expr.RecordUpdate continuation] }
                && ReadBooleanBranches(choice, out var yes, out var no)
                && yes is Expr.Call effect && TryFoldSourceConstant(no, out _))
            {
                decision = choice;
                selected = effect;
                update = continuation;
            }
            else
            {
                return false;
            }

            var arguments = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int width = arguments.Length;
            int last = width - 1;
            if (!DistinctBindings(arguments) || decision.Value is not Expr.Call
                {
                    Arguments: [Expr.RecordAccess { Value: Expr.Variable source } initial]
                } inspect || source.Name != arguments[last].Name
                || update is not
                {
                    Value: Expr.Variable state,
                    Fields: [
                        {
                            Index: var field, Value: Expr.Call
                            {
                                Arguments: [Expr.Tuple payload, Expr.RecordAccess { Value: Expr.Variable record } access]
                            } insert
                        }]
                } || source.Name != state.Name || source.Name != record.Name
                || initial.Name != update.Name || initial.Arity != update.Arity
                || access.Name != update.Name || access.Arity != update.Arity
                || !MatchesVariables(payload.Items, arguments[..last])
                || !MatchesVariables(selected.Arguments, literal is null ? arguments[..last] : arguments)
                || !TryResolveOrdinaryCallTarget(inspect, out _)
                || !TryResolveOrdinaryCallTarget(selected, out var module)
                || !TryResolveOrdinaryCallTarget(insert, out _))
            {
                return false;
            }

            int invalid = Label();
            int next = Label();
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                last,
                Term.A(initial.Name),
                initial.Arity
            );
            EmitFrameAllocation(width, width);
            for (int i = last; i >= 0; i--)
            {
                SaveOutgoingX(i, last - i);
            }

            owner.EmitTuplePart(last, initial.Index, 0);
            var inspected = EmitBranchCall(inspect, location);
            int unexpected = 0;
            if (literal is null)
            {
                unexpected = Label();
                EmitBooleanSelector(Label(), next, unexpected);
            }
            else
            {
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(literal);
            }

            for (int i = selected.Arguments.Count - 1; i >= 0; i--)
            {
                ReloadOutgoingY(last - i, i);
            }

            if (literal is null)
            {
                EmitBranchCall(selected, inspected);
            }
            else
            {
                if (module is not null)
                {
                    owner.EmitCallLine(selected, inspected);
                }

                EmitTerminalCallTail(
                    selected,
                    module,
                    true,
                    width
                );
            }

            Mark(next);
            EmitOwnedRecordHeap(last + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, last);
            for (int i = last; i > 0; i--)
            {
                owner.Operand(YRegisterTag, i);
            }

            EmitSavedRecordField(0, access.Index, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                last
            );
            EmitRangeTrim(last, 1);
            EmitBranchCall(insert, owner.lastEmittedLine);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitSavedRecordUpdate(update.Arity, field);
            owner.EmitFrameReturn(1);
            if (literal is null)
            {
                Mark(unexpected);
                owner.EmitLine(inspected);
                owner.Op(CaseEnd, XRegisterTag, 0);
            }

            EmitProjectionRecordError(initial, last, invalid);

            return true;
        }

        // Test the tag column before opening a frame. A bad record belongs
        // to the selected clause, while an unknown tag is a function_clause.
        private bool TryEmitTaggedRecordCalls(FunctionDefinition function, int failure)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses.Count < 2)
            {
                return false;
            }

            var rows = new List<(Atom Key, Expr.RecordAccess Read, Action Emit)>();
            var keys = new HashSet<Atom>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable item] },
                            Pattern.Variable state
                        ],
                        Body: Expr.RecordUpdate
                        {
                            Value: Expr.Variable source,
                            Fields: [{ Index: var field, Value: Expr.Call call }]
                        } update
                    } || !DistinctBindings(item, state) || source.Name != state.Name || !keys.Add(tag)
                    || !TryResolveOrdinaryCallTarget(call, out var module)
                    || call.Arguments.OfType<Expr.RecordAccess>().FirstOrDefault() is not { } read
                    || read.Name != update.Name || read.Arity != update.Arity
                    || read.Value is not Expr.Variable input || input.Name != source.Name)
                {
                    return false;
                }

                // After projecting the pair, X3 holds the payload and X1
                // still holds the record. The shared planner must reject
                // argument orders that overwrite either before its last use.
                var bindings = new Dictionary<string, (int Input, int Field)>(StringComparer.Ordinal)
                {
                    [item.Name] = (3, -1),
                    [state.Name] = (1, -1)
                };
                if (PlanCheckedRecordCallUpdate(
                    update.Arity,
                    field,
                    1,
                    call,
                    module,
                    bindings,
                    [],
                    read
                ) is not { } plan)
                {
                    return false;
                }

                rows.Add((tag, read, plan));
            }

            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            var arms = rows.OrderBy(row => row.Key, AtomDispatchOrder)
                .Select(row => (row.Key, row.Read, row.Emit, Entry: Label(), Invalid: Label())).ToArray();
            EmitAtomMatrixSelection(2, failure, arms.Select(arm => (arm.Key, arm.Entry)));
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Entry);
                owner.EmitRecordTest(
                    arm.Invalid,
                    XRegisterTag,
                    1,
                    Term.A(arm.Read.Name),
                    arm.Read.Arity
                );
                arm.Emit();
            }

            foreach (var arm in arms.Reverse())
            {
                EmitProjectionRecordError(arm.Read, 1, arm.Invalid);
            }

            return true;
        }

        private Action? PlanCheckedRecordCallUpdate(
            int recordWidth,
            int field,
            int source,
            Expr.Call call,
            string? module,
            IReadOnlyDictionary<string, (int Input, int Field)> fields,
            Term[] wrapper,
            Expr.RecordAccess? checkedRead = null
        )
        {
            var arguments = new List<(int Destination, int Input, int Field, Term? Constant)>();
            var overwritten = new HashSet<int>();
            for (int index = call.Arguments.Count - 1; index >= 0; index--)
            {
                Expr argument = call.Arguments[index];
                if (argument is Expr.Variable variable && fields.TryGetValue(variable.Name, out var projection)
                    && !overwritten.Contains(projection.Input))
                {
                    arguments.Add((index, projection.Input, projection.Field, null));
                }
                else if (checkedRead is not null && ReferenceEquals(argument, checkedRead) && !overwritten.Contains(source))
                {
                    arguments.Add((index, source, checkedRead.Index, null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(argument, out Term constant))
                {
                    arguments.Add((index, -1, -1, constant));
                }
                else
                {
                    return null;
                }

                overwritten.Add(index);
            }

            // An in-place projection may overwrite a register needed by a later clause.
            // The entry tests are complete by the time this body is emitted.
            return () =>
            {
                EmitFrameAllocation(Math.Max(source, arguments.Select(argument => argument.Input).DefaultIfEmpty(-1).Max()) + 1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    source,
                    YRegisterTag,
                    0
                );
                foreach (var (destination, input, index, constant) in arguments)
                {
                    if (constant is not null)
                    {
                        owner.EmitConstant(constant, destination);
                    }
                    else if (index >= 0)
                    {
                        owner.EmitTuplePart(input, index, destination);
                    }
                    else
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            input,
                            XRegisterTag,
                            destination
                        );
                    }
                }

                owner.EmitCallLine(call, checkedRead is null ? location : owner.lastEmittedLine);
                Call(module, call.Function, call.Arguments.Count);
                int recordHeap = recordWidth + 1;
                int wrapperHeap = wrapper.Length == 0 ? 0 : wrapper.Length + 2;
                owner.Op(TestHeap, BeamWire.UnsignedTag, recordHeap + wrapperHeap);
                owner.Operand(BeamWire.UnsignedTag, 1);
                EmitSavedRecordUpdate(recordWidth, field);
                if (wrapper.Length != 0)
                {
                    EmitRecordUpdateWrapper(wrapper);
                }
                owner.EmitFrameReturn(1);
            };
        }


        private bool TryEmitDeferredRecordCallUpdate(Clause clause, int failure)
        {
            if (clause is not
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match { Pattern: Pattern.Variable firstResult, Value: Expr.Call first },
                            Expr.Match { Pattern: Pattern.Variable secondResult, Value: Expr.Call second },
                            Expr.Tuple returned
                        ]
                    }
                }
                || first.Arguments is not [Expr.Literal firstConstant, Expr.Variable firstInput]
                || second.Arguments is not
                    [Expr.Variable key, Expr.Literal secondConstant, Expr.Variable value,
                        Expr.Tuple { Items: [Expr.Variable tupleKey, Expr.Variable tupleValue] }]
                || returned.Items.Count < 2
                || !returned.Items.Take(returned.Items.Count - 1).All(item => AttributeLiteral.TryNormalizeConstant(item, out _))
                || returned.Items[^1] is not Expr.RecordUpdate
                { Value: Expr.Variable state, Fields: [{ Value: Expr.Variable replacement } field] } update
                || key.Name != tupleKey.Name || firstResult.Name != tupleValue.Name || secondResult.Name != replacement.Name
                || !TryResolveOrdinaryCallTarget(first, out string? firstModule)
                || !TryResolveOrdinaryCallTarget(second, out string? secondModule))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var fields = new Dictionary<string, (int Input, int Field)>(StringComparer.Ordinal);
            var records = new List<(int Input, int Arity, Atom Tag)>();
            int stateInput = -1;
            for (int input = 0; input < clause.Patterns.Count; input++)
            {
                Pattern pattern = clause.Patterns[input];
                if (pattern is Pattern.Variable parameter)
                {
                    if (!Bind(parameter))
                    {
                        return false;
                    }

                    continue;
                }

                if (pattern is AliasPattern { Left: Pattern.Tuple aliased, Right: Pattern.Variable alias }
                    && alias.Name == state.Name && stateInput < 0 && Bind(alias))
                {
                    stateInput = input;
                    pattern = aliased;
                }

                if (pattern is not Pattern.Tuple tuple || !HasTupleTag(tuple, out Atom tag))
                {
                    return false;
                }

                records.Add((input, tuple.Items.Count, tag));
                for (int index = 1; index < tuple.Items.Count; index++)
                {
                    if (tuple.Items[index] is not Pattern.Variable member || !Bind(member))
                    {
                        return false;
                    }

                    if (member.Name != VariableScopeNames.Wildcard)
                    {
                        fields.Add(member.Name, (input, index));
                    }
                }
            }

            if (firstResult.Name == VariableScopeNames.Wildcard || secondResult.Name == VariableScopeNames.Wildcard
                || !Bind(firstResult) || !Bind(secondResult)
                || records.Count != 2 || stateInput < 0
                || !records.Any(record => record.Input == stateInput && record.Arity == update.Arity && record.Tag.Name == update.Name)
                || !fields.TryGetValue(firstInput.Name, out var firstField) || firstField.Input == stateInput
                || !fields.TryGetValue(key.Name, out var keyField) || keyField.Input != firstField.Input || keyField == firstField
                || !fields.TryGetValue(value.Name, out var valueField) || valueField.Input != stateInput
                || field.Index <= 0 || field.Index >= update.Arity)
            {
                return false;
            }

            foreach (var (input, arity, tag) in records)
            {
                EmitDetailRecordTest(
                    input,
                    arity,
                    tag,
                    failure
                );
            }

            EmitFrameAllocation(Math.Max(stateInput, firstField.Input) + 1, 2);
            owner.MoveRegister(
                XRegisterTag,
                stateInput,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                firstField.Input,
                YRegisterTag,
                1
            );
            owner.EmitTuplePart(firstField.Input, firstField.Field, 1);
            owner.EmitConstant(firstConstant.Value, 0);
            owner.EmitCallLine(first, location);
            Call(firstModule, first.Function, first.Arguments.Count);

            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitSavedField(1, keyField.Field, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitSavedField(0, valueField.Field, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitConstant(secondConstant.Value, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitCallLine(second, CallLocation(first, location));
            Call(secondModule, second.Function, second.Arguments.Count);

            owner.Op(TestHeap, BeamWire.UnsignedTag, update.Arity + returned.Items.Count + 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitSavedRecordUpdate(update.Arity, field.Index);
            owner.EmitTupleHeader(XRegisterTag, returned.Items.Count);
            foreach (Expr item in returned.Items.Take(returned.Items.Count - 1))
            {
                AttributeLiteral.TryNormalizeConstant(item, out Term constant);
                owner.LiteralOperand(constant);
            }

            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;

            bool Bind(Pattern.Variable variable) => variable.Name == VariableScopeNames.Wildcard || names.Add(variable.Name);

            void EmitSavedField(int slot, int index, int register)
            {
                owner.Op(GetTupleElement, YRegisterTag, slot);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(XRegisterTag, register);
            }
        }

        private void EmitSavedRecordUpdate(
            int arity,
            int index,
            int sourceSlot = 0,
            int valueRegister = 0,
            int destination = 0,
            bool fresh = false,
            bool properList = false
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern(!fresh && arity < RecordUpdateArityLimit ? "reuse" : "copy"));
            owner.Operand(BeamWire.UnsignedTag, arity);
            owner.EmitTypedRegister(sourceSlot, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, destination);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, index + 1);
            if (properList)
            {
                owner.EmitTypedRegister(valueRegister, ProperListTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, valueRegister);
            }
        }

        private bool TryEmitDeferredRecordFieldCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Sequence { Items: [Expr.Call first, Expr.Call second, var result] }
                }]
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || whole.Name == VariableScopeNames.Wildcard || shape is not Pattern.Tuple tuple
                || !HasTupleTag(tuple, out Atom tag)
                || !AttributeLiteral.TryNormalizeConstant(result, out Term constant)
                || second.Arguments is not [Expr.Variable field]
                || field.Name == whole.Name || field.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            int projection = -1;
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is not Pattern.Variable variable)
                {
                    return false;
                }

                if (variable.Name == VariableScopeNames.Wildcard)
                {
                    continue;
                }

                if (projection >= 0 || variable.Name != field.Name)
                {
                    return false;
                }

                projection = index;
            }

            if (projection < 0 || ReadEntryCall(first, [whole.Name]) is not { } prefix
                || ReadEntryCall(second, [field.Name]) is not { } call)
            {
                return false;
            }

            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                tag,
                owner.nextLabel - 2
            );
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitEntryCall(prefix);
            owner.Op(GetTupleElement, YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, projection);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 0);
            EmitEntryCall(call, CallLocation(first, location));
            if (!ReturnsLocalCallConstant(call, constant))
            {
                owner.EmitConstant(constant, 0);
            }
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitRecordFieldCallAndReturn(FunctionDefinition function)
        {
            if (function.Clauses.Count is < 1 or > 2
                || function.Clauses[^1] is not
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                Expr.Call
                        {
                            Module: not null, DynamicRemote: false, Arguments: [
                    Expr.RecordAccess { Value: Expr.Variable source } field,
                    Expr.Literal { Value: var format },
                    var listArgument
                ]
                        } call,
                Expr.Tuple { Items: [.., Expr.Variable retained] } reply
            ]
                    }
                } clause
                || !TryResolveOrdinaryCallTarget(call, out _)
                || source.Name != retained.Name || source.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            string? item = listArgument is Expr.List { Tail: null, Items: [Expr.Variable variableItem] }
                ? variableItem.Name : null;
            if (item == source.Name || item == VariableScopeNames.Wildcard
                || item is null && (!AttributeLiteral.TryNormalizeConstant(listArgument, out Term empty) || empty is not Nil))
            {
                return false;
            }

            var prefix = new List<Term>();
            foreach (Expr value in reply.Items.Take(reply.Items.Count - 1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(value, out Term constant))
                {
                    return false;
                }

                prefix.Add(constant);
            }

            var parameters = new List<string>();
            var checks = new List<(int Register, int Arity, Atom Tag)>();
            var bindings = new HashSet<string>(StringComparer.Ordinal);
            var nestedChecks = new List<(int Index, int Arity, Atom Tag)>();
            int nestedRegister = clause.Patterns.Count;
            int nestedInput = -1;
            int nestedField = -1;
            Term? nestedLiteral = null;
            foreach (Pattern pattern in clause.Patterns)
            {
                Pattern.Variable binding;
                if (pattern is Pattern.Variable variable)
                {
                    binding = variable;
                }
                else if (function.Clauses.Count == 1 && pattern is AliasPattern alias
                    && TryReadPatternAlias(alias, out var retainedBinding, out var shape)
                    && shape is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple
                    && tuple.Items.Skip(1).All(part => part is Pattern.Variable { Name: VariableScopeNames.Wildcard }))
                {
                    binding = retainedBinding;
                    checks.Add((parameters.Count, tuple.Items.Count, tag));
                }
                else if (function.Clauses.Count == 1 && nestedInput < 0 && nestedRegister < FirstReservedXRegister
                    && pattern is Pattern.Tuple outer
                    && ReadRetainedRecordCallProjection(
                        outer,
                        item,
                        nestedChecks,
                        out nestedField,
                        out nestedLiteral
                    ))
                {
                    nestedInput = parameters.Count;
                    binding = new Pattern.Variable(VariableScopeNames.Wildcard);
                }
                else
                {
                    return false;
                }

                if (binding.Name != VariableScopeNames.Wildcard && !bindings.Add(binding.Name))
                {
                    return false;
                }

                parameters.Add(binding.Name);
            }
            int record = parameters.IndexOf(source.Name);
            int element = item is null ? -1 : parameters.IndexOf(item);
            if (record < 0 || (nestedInput < 0 ? element < 0 : element >= 0))
            {
                return false;
            }

            int functionInfo = owner.nextLabel - 2;
            int failure;
            bool checkedRecord = checks.Any(check => check.Register == record
                && check.Arity == field.Arity && check.Tag.Name == field.Name);
            if (function.Clauses.Count == 2)
            {
                if (!TryEmitRetainedRecordCallAlternative(
                    function.Clauses[0],
                    record,
                    element,
                    field,
                    out failure
                ))
                {
                    return false;
                }
            }
            else
            {
                failure = checkedRecord ? 0 : Label();
            }

            for (int register = 0; register < clause.Patterns.Count; register++)
            {
                if (register == nestedInput)
                {
                    int input = register;
                    foreach (var (index, arity, tag) in nestedChecks)
                    {
                        if (index >= 0)
                        {
                            owner.EmitTuplePart(input, index, nestedRegister);
                            input = nestedRegister;
                        }

                        if (nestedLiteral is not null && index == nestedField)
                        {
                            owner.Op(ExactEqualTest, LabelTag, functionInfo);
                            owner.Operand(XRegisterTag, input);
                            owner.LiteralOperand(nestedLiteral);
                        }
                        else
                        {
                            EmitDetailRecordTest(
                                input,
                                arity,
                                tag,
                                functionInfo
                            );
                        }
                    }
                }

                foreach (var check in checks.Where(check => check.Register == register))
                {
                    EmitDetailRecordTest(
                        check.Register,
                        check.Arity,
                        check.Tag,
                        functionInfo
                    );
                }
            }

            if (!checkedRecord)
            {
                EmitDetailRecordTest(
                    record,
                    field.Arity,
                    Term.A(field.Name),
                    failure
                );
            }

            int live = item is null ? record + 1 : Math.Max(record, nestedInput < 0 ? element : nestedRegister) + 1;
            EmitFrameAllocation(live, 1, heapWords: item is null ? 0 : 2);
            owner.MoveRegister(
                XRegisterTag,
                record,
                YRegisterTag,
                0
            );
            if (item is not null && nestedInput >= 0)
            {
                element = record == 0 ? nestedRegister : 0;
                owner.EmitTuplePart(nestedRegister, nestedField, element);
            }

            if (item is not null)
            {
                owner.Op(PutList, XRegisterTag, element);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 2);
            }

            bool recordOverwritten = record == 2 && item is not null;
            owner.Op(GetTupleElement, recordOverwritten ? YRegisterTag : XRegisterTag, recordOverwritten ? 0 : record);
            owner.Operand(BeamWire.UnsignedTag, field.Index);
            owner.Operand(XRegisterTag, 0);
            if (item is null)
            {
                owner.EmitConstant(Nil.Value, 2);
            }

            owner.EmitConstant(format, 1);
            owner.EmitCallLine(call, location);
            owner.EmitStaticRemoteCall(call);
            EmitRetainedRecordReply(prefix);
            if (!checkedRecord)
            {
                Mark(failure);
                owner.Op(BadRecord, XRegisterTag, record);
            }

            return true;
        }

        private static bool ReadRetainedRecordCallProjection(
            Pattern.Tuple cursor,
            string? binding,
            List<(int Index, int Arity, Atom Tag)> checks,
            out int field,
            out Term? literal
        )
        {
            field = -1;
            literal = null;
            int incoming = -1;
            while (cursor.Items is [Pattern.Literal { Value: Atom tag }, ..])
            {
                checks.Add((incoming, cursor.Items.Count, tag));
                int selected = -1;
                for (int index = 1; index < cursor.Items.Count; index++)
                {
                    if (cursor.Items[index] is Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    {
                        continue;
                    }

                    if (selected >= 0)
                    {
                        return false;
                    }

                    selected = index;
                }

                if (selected < 0)
                {
                    return false;
                }

                if (cursor.Items[selected] is Pattern.Variable variable)
                {
                    field = selected;

                    return incoming >= 0 && variable.Name == binding;
                }

                if (cursor.Items[selected] is not Pattern.Tuple next)
                {
                    return false;
                }

                if (binding is null && checks.Any(check => check.Arity > 2) && next.Items is
                    [Pattern.Literal { Value: Atom nestedTag }, Pattern.Literal { Value: var nestedValue }])
                {
                    checks.Add((selected, 2, nestedTag));
                    literal = Term.Tuple(nestedTag, nestedValue);
                    field = selected;

                    return true;
                }

                incoming = selected;
                cursor = next;
            }

            return false;
        }

        private bool TryEmitRetainedRecordCallAlternative(
            Clause clause,
            int record,
            int selector,
            Expr.RecordAccess field,
            out int failure
        )
        {
            failure = 0;
            if (clause.Guard is not null || clause.Patterns[selector] is not Pattern.Literal { Value: Atom key }
                || clause.Patterns[record] is not AliasPattern alias
                || !TryReadPatternAlias(alias, out var retained, out var shape)
                || shape is not Pattern.Tuple tuple || tuple.Items.Count != field.Arity
                || tuple.Items[0] is not Pattern.Literal { Value: Atom tag } || tag.Name != field.Name
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable input] } call,
                    Expr.Tuple { Items: [.., Expr.Variable output] } reply
                ]
                } || output.Name != retained.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || retained.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { retained.Name, input.Name };
            if (names.Count != 2 || clause.Patterns.Where((_, index) => index != record && index != selector)
                .Any(pattern => pattern is not Pattern.Variable variable
                    || variable.Name != VariableScopeNames.Wildcard && !names.Add(variable.Name)))
            {
                return false;
            }

            int index = -1;
            for (int part = 1; part < tuple.Items.Count; part++)
            {
                if (tuple.Items[part] is not Pattern.Variable variable)
                {
                    return false;
                }

                if (variable.Name == VariableScopeNames.Wildcard)
                {
                    continue;
                }

                if (index >= 0 || variable.Name != input.Name || variable.Name == retained.Name)
                {
                    return false;
                }

                index = part;
            }

            var prefix = new List<Term>();
            foreach (Expr value in reply.Items.Take(reply.Items.Count - 1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(value, out Term constant))
                {
                    return false;
                }

                prefix.Add(constant);
            }

            if (index < 0)
            {
                return false;
            }

            int fallback = Label();
            failure = Label();
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, selector);
            owner.LiteralOperand(key);
            EmitDetailRecordTest(
                record,
                field.Arity,
                tag,
                failure
            );
            EmitFrameAllocation(record + 1, 1);
            owner.MoveRegister(
                XRegisterTag,
                record,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(record, index, 0);
            owner.EmitCallLine(call, location);
            owner.EmitStaticRemoteCall(call);
            EmitRetainedRecordReply(prefix);
            Mark(fallback);

            return true;
        }

        private void EmitRetainedRecordReply(IReadOnlyList<Term> prefix)
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, prefix.Count + 2);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitTupleHeader(XRegisterTag, prefix.Count + 1);
            foreach (Term constant in prefix)
            {
                owner.LiteralOperand(constant);
            }
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        private bool TryEmitPrefixedRecordField(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Patterns: [Pattern.Variable input], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable value,
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.RecordAccess { Value: Expr.Variable record } access]
                            } convert
                        },
                            Expr.RecordUpdate { Value: Expr.Variable target, Fields: [var field] } update
                        ]
                    }
                }] || !DistinctBindings(input, value) || record.Name != input.Name || target.Name != input.Name
                || update.Name != access.Name || update.Arity != access.Arity || field.Index != access.Index
                || field.Value is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Literal { Value: Cons prefix }, Right: Expr.Variable suffix
                } append || suffix.Name != value.Name
                || !localFunctions.TryGetValue((convert.Function, 1), out var mapper)
                || owner.IsDeclaredNative((convert.Function, 1)) || !entries.ContainsKey((convert.Function, 1)))
            {
                return false;
            }

            // A successful append is proper only if its right operand is.
            // Keep the type proof separate from the fresh-result copy hint.
            bool proper = mapper.Clauses.All(clause =>
                clause.Body is Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.BinaryToList, Arguments.Count: 1
                } binary && owner.ResolvesErlangBif(binary)
                || ProvesProperListReturn(
                    clause.Body,
                    [(convert.Function, 1)],
                    includeFlatten: true,
                    includeCons: true
                ));

            bool proven = HasProvenRecordInput(
                function,
                0,
                access.Name,
                access.Arity
            );
            int bad = 0;
            if (!proven)
            {
                bad = Label();
                EmitDetailRecordTest(
                    0,
                    access.Arity,
                    new Atom(access.Name),
                    bad
                );
            }

            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(0, access.Index, 0);
            var previous = EmitBranchCall(convert, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix, 0);
            EmitBranchCall(FoldAppendCall(append), previous);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitSavedRecordUpdate(
                update.Arity,
                field.Index,
                fresh: true,
                properList: proper
            );
            owner.EmitFrameReturn(1);
            if (!proven)
            {
                Mark(bad);
                if (access.SourceLine > 0)
                {
                    owner.EmitLine(new BeamSourceLocation(access.PreprocessorFile ?? location.File, access.SourceLine));
                }
                owner.Op(BadRecord, XRegisterTag, 0);
            }

            return true;
        }

        private bool TryEmitRecordFieldCallUpdate(FunctionDefinition function)
        {
            if (TryEmitPrefixedRecordField(function))
            {
                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Pattern.Tuple { Items: [Pattern.Literal { Value: Atom messageTag }, Pattern.Variable key] },
                    AliasPattern { Left: Pattern.Tuple statePattern, Right: Pattern.Variable state }
                  ], Body: Expr.Sequence
                  {
                      Items: [
                    Expr.Match
                      {
                          Pattern: Pattern.Variable result, Value: Expr.Call
                          {
                              Module: not null, DynamicRemote: false,
                              Arguments: [Expr.Variable inputKey, Expr.Literal { Value: Integer index }, Expr.Variable inputField]
                          } call
                      },
                    Expr.Tuple
                      {
                          Items: [Expr.Literal { Value: Atom reply }, Expr.RecordUpdate
                          {
                              Value: Expr.Variable oldState, Fields: [var field]
                          } update]
                      }
                  ]
                  }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable message, Pattern.Variable fallback],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call
                        {
                            Module: not null, DynamicRemote: false, Arguments: [
                        Expr.Literal { Value: var format }, Expr.List
                            {
                                Tail: null, Items: [
                            Expr.Literal { Value: Atom module }, Expr.Literal { Value: Integer line }, Expr.Variable logged
                        ]
                            }
                    ]
                        } log,
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom otherReply }, Expr.Variable returned] }
                  ]
                    }
                }
            ] || statePattern.Items is not [Pattern.Literal { Value: Atom recordTag }, ..]
                || update.Name != recordTag.Name || update.Arity != statePattern.Items.Count
                || field.Index <= 0 || field.Index >= update.Arity
                || statePattern.Items[field.Index] is not Pattern.Variable bound
                || statePattern.Items.Skip(1).Where((_, offset) => offset + 1 != field.Index)
                    .Any(pattern => pattern is not Pattern.Variable { Name: VariableScopeNames.Wildcard })
                || !DistinctBindings(
                    key,
                    state,
                    bound,
                    result
                ) || !DistinctBindings(message, fallback)
                || inputKey.Name != key.Name || inputField.Name != bound.Name || oldState.Name != state.Name
                || field.Value is not Expr.Variable replacement || replacement.Name != result.Name
                || logged.Name != message.Name || returned.Name != fallback.Name || !reply.Equals(otherReply))
            {
                return false;
            }

            int other = Label();
            EmitDetailRecordTest(
                0,
                2,
                messageTag,
                other
            );
            EmitDetailRecordTest(
                1,
                update.Arity,
                recordTag,
                other
            );
            owner.Op(Allocate, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(1, field.Index, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitConstant(index, 1);
            var previous = location;
            EmitWindowCall(call, ref previous);
            owner.Op(TestHeap, BeamWire.UnsignedTag, update.Arity + 4);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitSavedRecordUpdate(update.Arity, field.Index);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(reply);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(other);
            owner.EmitLoggedReply(
                log,
                format,
                module,
                line,
                reply,
                previous,
                stateRegister: 1
            );

            return true;
        }
    }
}
