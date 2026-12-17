using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedListEffects(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return TryEmitFinalHeadProjection(function)
                || TryEmitGuardedCounterEffect(function, failure)
                || TryEmitTaggedTailEffects(function, failure)
                || TryEmitPairTailEffects(function, failure)
                || TryEmitAdjacentListCalls(function)
                || TryEmitMeasuredListCalls(function);
        }

        private bool TryEmitFinalHeadProjection(FunctionDefinition function)
        {
            if (function.Arity == 0 || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable value] }],
                        Tail: Pattern.Variable tail
                    }], Body: Expr.Call use
                } first,
                { Guard: null, Patterns: [.., Pattern.Variable unused], Body: Expr.Call other } second]
                || !IsWildcard(tail) || !IsWildcard(unused) || !HasUnconditionalParameters(second)
                || !TryResolveOrdinaryCallTarget(use, out _) || !TryResolveOrdinaryCallTarget(other, out _)
                || other.Arguments.Count != function.Arity || !TryFoldSourceConstant(other.Arguments[^1], out var fallback))
            {
                return false;
            }

            int input = function.Arity - 1;
            var prefix = first.Patterns.Take(input).OfType<Pattern.Variable>().ToArray();
            var replacement = second.Patterns.Take(input).Cast<Pattern.Variable>().ToArray();
            if (prefix.Length != input || !DistinctBindings([.. prefix, value]) || !DistinctBindings(replacement)
                || !MatchesVariables(use.Arguments, [.. prefix, value])
                || !MatchesVariables(other.Arguments.Take(input).ToArray(), replacement))
            {
                return false;
            }

            // The last argument is dead on both edges. Destructive head extraction
            // would be unsound if a failed tag test needed the original list.
            int miss = Label();
            owner.EmitNonemptyList(input, miss);
            owner.Op(GetHead, XRegisterTag, input);
            owner.Operand(XRegisterTag, input);
            EmitDetailRecordTest(
                input,
                2,
                key,
                miss
            );
            owner.EmitTuplePart(input, 1, input);
            EmitPreparedTail(use, location);
            Mark(miss);
            owner.EmitConstant(fallback, input);
            EmitPreparedTail(other, location);

            return true;
        }

        private bool TryEmitGuardedCounterEffect(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Variable { }, Pattern.Literal { Value: Integer stop }], Body: var done },
                {
                    Patterns: [Pattern.Variable state, Pattern.Variable count],
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable guard, Right: Expr.Literal { Value: Integer bound } },
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [Expr.Variable input, ..] } effect,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable saved, Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer step }
                            } update]
                        } loop]
                    }
                }]
                || !DistinctBindings(state, count) || !TryFoldSourceConstant(done, out var result)
                || state.Name != input.Name || state.Name != saved.Name || count.Name != guard.Name || count.Name != value.Name
                || !TryResolveOrdinaryCallTarget(effect, out _) || loop.Function != function.Name
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            var constants = new List<(int Destination, Term Value)>();
            for (int index = 1; index < effect.Arguments.Count; index++)
            {
                if (!TryFoldSourceConstant(effect.Arguments[index], out var literal))
                {
                    return false;
                }

                constants.Add((index, literal));
            }

            int more = Label();
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(stop);
            owner.EmitLiteralReturn(result);
            Mark(more);
            owner.Op(IsLess, LabelTag, failure);
            owner.LiteralOperand(bound);
            owner.Operand(XRegisterTag, 1);
            EmitBranchFrame(2, 0);
            owner.EmitIndependentCallMoves(constants);
            var previous = EmitBranchCall(effect, location);
            owner.EmitArithmeticLine(update.SourceLine, ref previous);
            EmitCheckedArithmetic(update.Operator, 0);
            // Term order admits non-numbers. The effect must precede any badarith.
            owner.EmitTypedRegister(
                0,
                AnyTypeBits,
                lower: TermOrderLowerBound(bound),
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, 2);

            return true;
        }

        private bool TryEmitTaggedTailEffects(FunctionDefinition function, int failure)
        {
            int arity = function.Arity;
            int input = arity - 1;
            if (arity < 2 || arity + 1 >= FirstReservedXRegister || function.Clauses.Count < 4
                || function.Clauses[0] is not { Guard: null, Body: Expr.Call empty } nil
                || ListEntryTest(nil.Patterns[input]) != IsNil
                || !HasUnconditionalParameters(nil with { Patterns = nil.Patterns.Take(input).ToArray() })
                || !TryResolveOrdinaryCallTarget(empty, out _) || empty.Arguments.Count != arity
                || !TryFoldSourceConstant(empty.Arguments[input], out var last) || last is not Nil
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            var constants = new List<(int Destination, Term Value)>();
            for (int index = 0; index < input; index++)
            {
                if (empty.Arguments[index] is Expr.Variable variable
                    && nil.Patterns[index] is Pattern.Variable binding && variable.Name == binding.Name && !IsWildcard(binding))
                {
                    continue;
                }

                if (!TryFoldSourceConstant(empty.Arguments[index], out var literal))
                {
                    return false;
                }

                constants.Add((index, literal));
            }

            var rows = function.Clauses.Skip(1).ToArray();
            var effects = new List<Expr.Call>();
            for (int index = 0; index < rows.Length; index++)
            {
                var row = rows[index];
                var prefix = row.Patterns.Take(input).OfType<Pattern.Variable>().ToArray();
                if (row.Guard is not null || prefix.Length != input
                    || row.Patterns[input] is not Pattern.List { Items: [var item], Tail: Pattern.Variable tail }
                    || !DistinctBindings([.. prefix, tail]))
                {
                    return false;
                }

                Expr next = row.Body;
                if (index == rows.Length - 1)
                {
                    if (!IsWildcard(item))
                    {
                        return false;
                    }
                }
                else
                {
                    if (item is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable payload] }
                        || !DistinctBindings([.. prefix, tail, payload])
                        || row.Body is not Expr.Sequence { Items: [Expr.Call action, var continuation] }
                        || action.Arguments.Count < 1 || action.Arguments.Count > arity
                        || !MatchesVariables(action.Arguments, [.. prefix.Take(action.Arguments.Count - 1), payload])
                        || !TryResolveOrdinaryCallTarget(action, out _))
                    {
                        return false;
                    }

                    next = continuation;
                    effects.Add(action);
                }

                if (next is not Expr.Call { Module: null, DynamicRemote: false } loop
                    || loop.Function != function.Name || !MatchesVariables(loop.Arguments, [.. prefix, tail]))
                {
                    return false;
                }
            }

            if (ReadConsHeadTupleGroups(
                rows,
                input,
                rows.Length,
                true,
                rows.Select(ReadStructuralEntryUnusedFields).ToArray(),
                true
            ) is not [{ Fields: [0, 1], ReuseHead: true }] groups)
            {
                return false;
            }

            int target = owner.LocalCallTarget(function.Name, arity, entry);
            int end = Label();
            int skip = Label();
            owner.EmitNonemptyList(input, end);
            owner.EmitListParts(
                input,
                XRegisterTag,
                arity,
                XRegisterTag,
                input
            );
            EmitConsHeadTupleGroups(
                groups,
                arity,
                arity + 1,
                skip,
                (branch, _) =>
                {
                    var effect = effects[branch];
                    EmitSavedLoopPrefix(arity);
                    owner.MoveRegister(
                        XRegisterTag,
                        arity,
                        XRegisterTag,
                        effect.Arguments.Count - 1
                    );
                    EmitBranchCall(effect, location);
                    EmitRestoredLoop(target, arity);
                }
            );
            Mark(skip);
            EmitTailLocal(target, arity, null);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, input, failure);
            owner.EmitIndependentCallMoves(constants);
            EmitPreparedTail(empty, location);

            return true;
        }

        private void EmitSavedLoopPrefix(int arity)
        {
            EmitFrameAllocation(arity + 1, arity);
            for (int slot = 0; slot < arity; slot++)
            {
                SaveOutgoingX(arity - 1 - slot, slot);
            }
        }

        private void EmitRestoredLoop(int target, int arity)
        {
            for (int slot = 0; slot < arity; slot++)
            {
                ReloadOutgoingY(slot, arity - 1 - slot);
            }

            EmitTailLocal(target, arity, arity);
        }

        private sealed record AppendedListEffect(
            Expr.Call Produce,
            Term[] Prefix,
            Expr.Binary Append,
            Term Suffix,
            Expr.Call Effect
        );

        private AppendedListEffect? ReadAppendedListEffect(Clause row, FunctionDefinition function, bool repeats)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Pattern.Variable state, Pattern.Variable context, var last],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable middle, Value: Expr.Call produce },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable source, Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: var prefix,
                                Right: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable variable, Right: var suffix } append
                            }, Expr.List { Items: [Expr.Variable element], Tail: null }]
                        } effect, ..]
                    } sequence
                }
                || !MatchesVariables(produce.Arguments, state) || source.Name != state.Name || variable.Name != middle.Name
                || !TryResolveOrdinaryCallTarget(produce, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryFoldSourceConstant(suffix, out var end) || ReadFoldedListMapperPrefix(prefix) is not { Length: > 0 } values)
            {
                return null;
            }

            if (repeats)
            {
                if (last is not Pattern.List { Items: [Pattern.Variable value], Tail: Pattern.Variable tail }
                    || value.Name != element.Name || !DistinctBindings([state, context, value, tail, middle])
                    || sequence.Items is not [_, _, Expr.Call { Module: null, DynamicRemote: false } recur]
                    || recur.Function != function.Name || !MatchesVariables(
                        recur.Arguments,
                        state,
                        context,
                        tail
                    ))
                {
                    return null;
                }
            }
            else if (last is not Pattern.Variable item || item.Name != element.Name || sequence.Items.Count != 2
                || !DistinctBindings([state, context, item, middle]))
            {
                return null;
            }

            return new AppendedListEffect(
                produce,
                values,
                append,
                end,
                effect
            );
        }

        private void EmitAppendedListEffect(AppendedListEffect plan, int? target)
        {
            if (target.HasValue)
            {
                EmitBranchFrame(4, 0);
            }
            else
            {
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
            }

            var at = EmitBranchCall(plan.Produce, location);
            owner.EmitConstant(plan.Suffix, 1);
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap((plan.Prefix.Length + 1) * ConsHeapWords, 1);
            for (int index = plan.Prefix.Length - 1; index >= 0; index--)
            {
                EmitBranchCons(() => owner.LiteralOperand(plan.Prefix[index]), 0, 0);
            }

            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            if (target is int entry)
            {
                EmitRangeTrim(1, 3);
                ReloadOutgoingY(2, 0);
                EmitBranchCall(plan.Effect, at);
                EmitRestoredLoop(entry, 3);
            }
            else
            {
                ReloadOutgoingY(1, 0);
                EmitBranchTail(plan.Effect, 2, at);
            }
        }

        private bool TryEmitPairTailEffects(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count is not (2 or 4)
                || function.Clauses[0] is not { Guard: null, Patterns: [Pattern.Variable { }, Pattern.Variable { }, var nil] } empty
                || ListEntryTest(nil) != IsNil || !HasUnconditionalParameters(empty with { Patterns = empty.Patterns.Take(2).ToArray() })
                || !TryFoldSourceConstant(empty.Body, out var result)
                || function.Clauses[1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable state, Pattern.Variable context, Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }], Tail: Pattern.Variable tail
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, var transform, Expr.Variable payload] } work,
                        Expr.Call { Module: null, DynamicRemote: false } loop]
                    }
                }
                || !DistinctBindings([state, context, key, value, tail])
                || state.Name != first.Name || context.Name != second.Name || value.Name != payload.Name
                || loop.Function != function.Name || !MatchesVariables(
                    loop.Arguments,
                    state,
                    context,
                    tail
                )
                || !TryResolveOrdinaryCallTarget(work, out _) || !entries.TryGetValue((function.Name, 3), out int entry))
            {
                return false;
            }

            AppendedListEffect? untagged = null;
            AppendedListEffect? improper = null;
            Expr.Call? mapper = null;
            CallArgumentConstructions? plan = null;
            if (function.Clauses.Count == 4)
            {
                if (transform is not Expr.Variable raw || raw.Name != key.Name
                    || (untagged = ReadAppendedListEffect(function.Clauses[2], function, true)) is null
                    || (improper = ReadAppendedListEffect(function.Clauses[3], function, false)) is null)
                {
                    return false;
                }
            }
            else
            {
                if (transform is not Expr.Call map || !TryResolveOrdinaryCallTarget(map, out _)
                    || (plan = ReadLiveListCall(map, new(), new() { [key.Name] = 0 })) is null)
                {
                    return false;
                }

                mapper = map;
            }

            int target = owner.LocalCallTarget(function.Name, 3, entry);
            int nonCons = Label();
            int unmatched = untagged is null ? failure : Label();
            owner.EmitNonemptyList(2, nonCons);
            // A function_clause edge needs all three incoming arguments intact.
            int rest = untagged is null ? 4 : 2;
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                rest
            );
            owner.EmitTupleCheck(3, 2, unmatched);
            var at = location;
            if (mapper is not null && plan is not null)
            {
                EmitFrameAllocation(5, 4, plan.Constructions.Sum(item => item.HeapWords));
                SaveOutgoingX(rest, 1);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                owner.EmitTuplePart(3, 0, 0);
                owner.Op(GetTupleElement, XRegisterTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 0);
                EmitCallArgumentConstructions(plan, -1, heapChecked: true);
                at = EmitBranchCall(mapper, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(0, 3);
                ReloadOutgoingY(2, 1);
                EmitRangeTrim(1, 3);
                ReloadOutgoingY(2, 0);
            }
            else
            {
                EmitSavedLoopPrefix(3);
                owner.EmitTuplePart(3, 0, 2);
                owner.EmitTuplePart(3, 1, 3);
            }

            EmitBranchCall(work, at);
            EmitRestoredLoop(target, 3);
            if (untagged is not null)
            {
                Mark(unmatched);
                EmitAppendedListEffect(untagged, target);
            }

            Mark(nonCons);
            int bad = improper is null ? failure : Label();
            owner.EmitNilTest(XRegisterTag, 2, bad);
            owner.EmitLiteralReturn(result);
            if (improper is not null)
            {
                Mark(bad);
                EmitAppendedListEffect(improper, null);
            }

            return true;
        }

        // Reuse the ordinary call constructor for occupancy, suffix folding, live
        // counts and heap words. A second call can keep its predecessor in X0.
        private static CallArgumentConstructions? ReadLiveListCall(
            Expr.Call call,
            Dictionary<string, int> saved,
            Dictionary<string, int> inputs,
            bool protectResult = false
        )
        {
            if (call.Arguments is not [Expr.List { Tail: null } list]
                || list.Items.Any(item => item is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(item, out _))
                || ReadCallArgumentConstructions(
                    call.Arguments,
                    -1,
                    saved,
                    inputs: inputs,
                    preserveX0: protectResult
                ) is not { Constructions.Count: > 0, Loads.Count: 0, Constants.Count: 0 } plan)
            {
                return null;
            }

            return plan;
        }

        internal bool TryEmitAdjacentListCalls(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable state, Pattern.Variable argument, Pattern.Variable value],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable left, Value: Expr.Call a },
                        Expr.Match { Pattern: Pattern.Variable right, Value: Expr.Call b },
                        Expr.Call { Arguments: [Expr.Variable s, Expr.Variable l, Expr.List { Items: [Expr.Variable v], Tail: null }] } first,
                        Expr.Call { Arguments: [Expr.Variable t, Expr.Variable r, var end] } second]
                    }
                }]
                || !DistinctBindings([state, argument, value, left, right])
                || s.Name != state.Name || t.Name != state.Name || l.Name != left.Name || r.Name != right.Name || v.Name != value.Name
                || !TryFoldSourceConstant(end, out var final) || !TryResolveOrdinaryCallTarget(a, out _) || !TryResolveOrdinaryCallTarget(b, out _)
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || ReadLiveListCall(a, new(), new() { [argument.Name] = 1 }) is not { } firstList
                || ReadLiveListCall(
                    b,
                    new() { [argument.Name] = 1 },
                    new(),
                    true
                ) is not { } secondList)
            {
                return false;
            }

            EmitFrameAllocation(3, 3, firstList.Constructions.Sum(item => item.HeapWords));
            for (int slot = 0; slot < 3; slot++)
            {
                SaveOutgoingX(2 - slot, slot);
            }

            EmitCallArgumentConstructions(firstList, -1, heapChecked: true);
            var at = EmitBranchCall(a, location);
            EmitCallArgumentConstructions(secondList, -1, spillSlot: 1);
            at = EmitBranchCall(b, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 3);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 2);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(first, at);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(final, 2);
            ReloadOutgoingY(1, 0);
            EmitBranchTail(second, 2, at);

            return true;
        }

        private bool TryEmitMeasuredListCalls(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable state, Pattern.Variable width, Pattern.Variable key, Pattern.Variable value],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable modifier, Value: Expr.Call mode },
                        Expr.Match { Pattern: Pattern.Variable label, Value: Expr.Call renderKey },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable used,
                            Value: Expr.Call { Arguments: [Expr.List { Items: [Expr.Call measureKey, Expr.Variable limit], Tail: null } pair] } constrain
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable spare,
                            Value: Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable total, Right: Expr.Variable taken } amount
                        },
                        Expr.Match { Pattern: Pattern.Variable left, Value: Expr.Call leftCall },
                        Expr.Match { Pattern: Pattern.Variable right, Value: Expr.Call rightCall },
                        Expr.Call output,
                        Expr.Match { Pattern: Pattern.Variable text, Value: Expr.Call renderValue },
                        Expr.Match { Pattern: Pattern.Variable length, Value: Expr.Call measureValue },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable size, Right: Expr.Variable capacity },
                                Body: Expr.Call fits
                            },
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: Expr.Sequence
                                {
                                    Items: [Expr.Call { Arguments: [Expr.Variable target, var message, var args] } start,
                                    Expr.Match { Pattern: Pattern.Variable last, Value: Expr.Call overflow },
                                    Expr.Call finish]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings([state, width, key, value, modifier, label, used, spare, left, right, text, length, last])
                || !MatchesVariables(mode.Arguments, state)
                || !MatchesVariables(renderKey.Arguments, key, modifier) || !MatchesVariables(measureKey.Arguments, label)
                || limit.Name != width.Name || total.Name != width.Name || taken.Name != used.Name
                || !ReadsSingleton(output, left, label) || !MatchesVariables(renderValue.Arguments, value, modifier)
                || !MatchesVariables(measureValue.Arguments, text) || size.Name != length.Name || capacity.Name != spare.Name
                || !ReadsSingleton(fits, right, text) || !ReadsSingleton(finish, last, value)
                || target.Name != state.Name || !TryFoldSourceConstant(message, out var prompt) || !TryFoldSourceConstant(args, out var options))
            {
                return false;
            }

            bool ReadsSingleton(Expr.Call call, Pattern.Variable format, Pattern.Variable member)
            {
                return call.Arguments is [Expr.Variable device, Expr.Variable template, Expr.List { Items: [Expr.Variable item], Tail: null }]
                    && device.Name == state.Name && template.Name == format.Name && item.Name == member.Name;
            }

            Expr.Call[] calls = [mode, renderKey, measureKey, constrain, leftCall, rightCall, output,
                renderValue, measureValue, fits, start, overflow, finish];
            if (calls.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            // The nested argument has already been computed in X0. Substitute
            // only this input to the constructor, retaining the original call line.
            var prepared = constrain with { Arguments = [pair with { Items = [new Expr.Variable(used.Name), limit] }] };
            if (ReadLiveListCall(prepared, new() { [width.Name] = 5 }, new() { [used.Name] = 0 }) is not { } bounded
                || ReadLiveListCall(leftCall, new() { [modifier.Name] = 4 }, new() { [used.Name] = 0 }) is not { Live: 1 } a
                || ReadLiveListCall(
                    rightCall,
                    new() { [modifier.Name] = 4, [spare.Name] = 1 },
                    new(),
                    true
                ) is not { } b
                || ReadLiveListCall(overflow, new() { [modifier.Name] = 1, [width.Name] = 2 }, new()) is not { } c)
            {
                return false;
            }

            int split = Label();
            EmitBranchFrame(4, 3);
            var at = EmitBranchCall(mode, location);
            ReloadOutgoingY(4, 1);
            SaveOutgoingX(0, 4);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(renderKey, at);
            SaveOutgoingX(0, 2);
            at = EmitBranchCall(measureKey, at);
            EmitCallArgumentConstructions(bounded, -1);
            at = EmitBranchCall(constrain, at);
            owner.EmitArithmeticLine(amount.SourceLine, ref at);
            EmitCheckedArithmetic(amount.Operator, 1);
            owner.Operand(YRegisterTag, 5);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);

            EmitCallArgumentConstructions(a, -1);
            at = EmitBranchCall(leftCall, at);
            EmitCallArgumentConstructions(b, -1, spillSlot: 0);
            at = EmitBranchCall(rightCall, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 2);
            ReloadOutgoingY(6, 3);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(output, at);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(renderValue, at);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(measureValue, at);
            owner.Op(IsLess, LabelTag, split);
            owner.Operand(XRegisterTag, 0);
            // Successful subtraction proves number, with no integer-only promise.
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(6, 0);
            EmitBranchTail(fits, 7, at);

            Mark(split);
            owner.EmitConstant(prompt, 1);
            owner.EmitConstant(options, 2);
            EmitRangeTrim(3, 4);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(start, at);
            EmitCallArgumentConstructions(c, -1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            at = EmitBranchCall(overflow, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitBranchTail(finish, 2, at);

            return true;
        }

        private bool TryEmitProjectedCallResults(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return TryEmitSavedSelectorFallback(function)
                || TryEmitNestedMapArgument(function)
                || TryEmitOptionalMapAppend(function)
                || TryEmitSharedNestedListChoice(function);
        }

        private bool TryEmitSavedSelectorFallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [],
                    Body: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal key], Body: Expr.Call tail },
                        {
                            Guard: null, Patterns: [Pattern.Variable saved],
                            Body: Expr.Case
                            {
                                Value: Expr.Call probe,
                                Clauses: [
                                {
                                    Patterns: [Pattern.Variable item],
                                    Guard: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable checkedItem] } test,
                                    Body: var result
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable other],
                                    Body: Expr.Variable fallback
                                }]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(saved, item) || saved.Name != fallback.Name || item.Name != checkedItem.Name
                || other.Name == saved.Name || !owner.ResolvesErlangBif(test) || TypeGuardOpcode(test) == 0
                || !TryFoldSourceConstant(result, out var literal)
                || ReadEntryCall(read, []) is not { } initial || ReadEntryCall(tail, []) is not { } success
                || ReadEntryCall(probe, []) is not { } check)
            {
                return false;
            }

            int failed = Label();
            int restore = Label();
            EmitBranchFrame(0, 1);
            EmitEntryCall(initial);
            var at = CallLocation(read, location);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key.Value);
            EmitEntryCallArguments(success);
            EmitPreparedFrameTail(success, at, 1);
            Mark(failed);
            EmitEntryCall(check, at);
            owner.Op(TypeGuardOpcode(test), LabelTag, restore);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(literal, 0);
            owner.EmitFrameReturn(1);
            Mark(restore);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitNestedMapArgument(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Map { Base: null } map },
                            Expr.Call tail]
                    }
                }]
                || !DistinctBindings(input, binding) || !TryResolveOrdinaryCallTarget(tail, out var module)
                || module is null or ErlangModuleNames.Module || tail.Arguments.Count >= FirstReservedXRegister
                || LocalFunctionEntries.Walk(map).OfType<Expr.Map>().Where(item => item.Base is not null).ToArray()
                    is not [{ Base: Expr.Variable source, Fields.Count: > 0, FailureSourceLine: > 0 } update]
                || source.Name != input.Name || LocalFunctionEntries.Walk(map).OfType<Expr.Variable>().Count() != 1
                || update.Fields.Any(field => field.Exact || !TryFoldSourceConstant(field.Value, out _))
                || ReadDirectMapFields(update) is not { } fields || fields.Count != update.Fields.Count
                || tail.Arguments.OfType<Expr.Variable>().ToArray() is not [var passed] || passed.Name != binding.Name
                || tail.Arguments.Any(argument => argument is not Expr.Variable && !TryFoldSourceConstant(argument, out _)))
            {
                return false;
            }

            // Extract the only throwing subexpression. Everything else is a
            // literal or an ordinary tuple/list/map constructor. Its result
            // can replace X0 once the badmap edge has been separated.
            var arguments = tail.Arguments.Select(argument => ReferenceEquals(argument, passed) ? Replace(map) : argument).ToArray();
            if (ReadCallArgumentConstructions(
                arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: new Dictionary<string, int> { [input.Name] = 0 },
                allowMap: true
            ) is not { } plan)
            {
                return false;
            }

            int bad = Label();
            EmitMapTest(0, bad);
            EmitMapInstruction(
                false,
                0,
                0,
                1,
                fields.Count
            );
            foreach (var (key, value) in fields)
            {
                owner.LiteralOperand(key);
                TryFoldSourceConstant(value, out var constant);
                owner.LiteralOperand(constant);
            }

            EmitCallArgumentConstructions(plan, -1);
            EmitRegisterTailTarget(tail with { Module = module }, arguments.Length);
            Mark(bad);
            EmitBadMapTuple(0);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));

            return true;

            Expr Replace(Expr expression) => expression switch
            {
                Expr.Map nested when ReferenceEquals(nested, update) => source,
                Expr.Map outer => outer with
                {
                    Fields = outer.Fields.Select(field => field with { Value = Replace(field.Value) }).ToArray()
                },
                Expr.Tuple tuple => new Expr.Tuple(tuple.Items.Select(Replace).ToArray()),
                Expr.List list => new Expr.List(list.Items.Select(Replace).ToArray(), list.Tail is null ? null : Replace(list.Tail)),
                _ => expression
            };
        }

        private bool TryEmitOptionalMapAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable optional, Value: Expr.Case
                            {
                                Value: Expr.Call read, Clauses: [
                                { Guard: null, Patterns: [Pattern.Tuple expected], Body: var none },
                                {
                                    Guard: null, Patterns: [var other],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Call { Arguments: [] } query },
                                            Expr.List { Tail: null, Items: [Expr.Map { Base: null } present] }]
                                    }
                                }]
                            }
                        },
                        Expr.Match { Pattern: Pattern.Variable fixedItem, Value: var fixedValue },
                        Expr.Match { Pattern: Pattern.Variable dynamicItem, Value: Expr.Map { Base: null } dynamicMap },
                        Expr.Match { Pattern: Pattern.Variable prefix, Value: Expr.Call { Arguments: [] } load },
                        Expr.Match { Pattern: Pattern.Variable settings, Value: var configuration },
                        Expr.Tuple
                        {
                            Items: [var tag, Expr.Tuple
                            {
                                Items: [
                            Expr.Variable flags,
                            Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable start,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable middle,
                                        Right: Expr.List { Tail: null, Items: [Expr.Variable head, Expr.Variable last] }
                                    } inner
                                } outer]
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    optional,
                    value,
                    fixedItem,
                    dynamicItem,
                    prefix,
                    settings
                )
                || !IsWildcard(other) || !TryFoldSourceConstant(none, out var empty) || empty is not Nil
                || !TryFoldSourceConstant(fixedValue, out var fixedTerm) || !TryFoldSourceConstant(configuration, out var options)
                || !TryFoldSourceConstant(tag, out var label) || flags.Name != settings.Name || start.Name != prefix.Name
                || middle.Name != optional.Name || head.Name != fixedItem.Name || last.Name != dynamicItem.Name
                || ReadEntryCall(read, []) is not { } initial || !TryResolveOrdinaryCallTarget(query, out _)
                || !TryResolveOrdinaryCallTarget(load, out _))
            {
                return false;
            }

            var elements = new List<Term>();
            foreach (var member in expected.Items)
            {
                if (ReadClosedListPattern(member) is not { } element)
                {
                    return false;
                }

                elements.Add(element);
            }

            // The first producer supplies X0. The second map overwrites the
            // saved input only after all of its field expressions are built.
            if (ReadCallArgumentConstructions(
                [present],
                -1,
                new Dictionary<string, int>(),
                inputs: new Dictionary<string, int> { [value.Name] = 0 },
                allowMap: true
            ) is not { Moves.Count: 0 } first
                || ReadCallArgumentConstructions(
                    [dynamicMap],
                    -1,
                    new Dictionary<string, int> { [input.Name] = 1 },
                    inputs: new Dictionary<string, int>(),
                    allowMap: true
                ) is not { Moves.Count: 0 } second
                || second.Constructions is not [.., { MapLive: not null }])
            {
                return false;
            }

            int create = Label();
            int ready = Label();
            EmitBranchFrame(1, 1);
            EmitEntryCall(initial);
            owner.Op(ExactEqualTest, LabelTag, create);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.Tuple(elements.ToArray()));
            owner.EmitConstant(empty, 0, YRegisterTag);
            JumpTo(ready);
            Mark(create);
            var at = EmitBranchCall(query, CallLocation(read, location));
            EmitCallArgumentConstructions(first, -1);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            SaveOutgoingX(0, 0);
            Mark(ready);
            EmitCallArgumentConstructions(second, -1, finalMapSlot: 1);
            at = EmitBranchCall(load, at);

            // ++ associates to the right. Keep the outer prefix in the
            // vacated map slot until the inner append has returned.
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.LiteralOperand(fixedTerm), 1, 1);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(1);
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(0);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(options);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(label);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private sealed record ConvertedMapTail(Expr.Call Conversion, CallArgumentConstructions Fields, Expr.Call Tail);

        private ConvertedMapTail? ReadConvertedMapTail(Expr expression, Pattern.Variable value, Pattern.Variable saved)
        {
            if (expression is not Expr.Call { Arguments: [Expr.Map { Base: null } map] } tail
                || !TryResolveOrdinaryCallTarget(tail, out _)
                || map.Fields.Select(field => field.Value).OfType<Expr.Call>().ToArray()
                    is not [{ Arguments: [Expr.Variable source] } conversion]
                || source.Name != value.Name || !TryResolveOrdinaryCallTarget(conversion, out _)
                || LocalFunctionEntries.Walk(map).OfType<Expr.Variable>().Count(item => item.Name == source.Name) != 1
                || !map.Fields.Any(field => field.Value is Expr.Variable read && read.Name == saved.Name))
            {
                return null;
            }

            var prepared = map with
            {
                Fields = map.Fields.Select(field => ReferenceEquals(field.Value, conversion)
                    ? field with { Value = source } : field).ToArray()
            };
            if (ReadCallArgumentConstructions(
                [prepared],
                -1,
                new Dictionary<string, int> { [saved.Name] = 0 },
                inputs: new Dictionary<string, int> { [source.Name] = 0 },
                allowMap: true
            ) is not { Moves.Count: 0 } fields)
            {
                return null;
            }

            return new(conversion, fields, tail);
        }

        private sealed record EnabledPairCall(
            Expr.Case Decision,
            Expr.Call Allow,
            Expr.Call Invoke,
            Term Metadata,
            Term Level,
            Term Message,
            Expr.Call? Prepare,
            Term? Constant
        );

        private EnabledPairCall? ReadEnabledPairCall(
            Expr expression,
            Pattern.Variable key,
            Pattern.Variable value,
            bool prepare
        )
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal, Expr.Literal] } allow,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                        Body: Expr.Call
                        {
                            Module: ErlangModuleNames.Module, Function: AutoImportNames.Apply, DynamicRemote: false,
                            Arguments: [Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom method }, Expr.List list]
                        } apply
                    },
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                        Body: Expr.Literal
                    }]
                } decision || !TryResolveOrdinaryCallTarget(allow, out _))
            {
                return null;
            }

            // Static apply/3 may become a direct call only for a complete
            // proper argument list. Preserve the apply site and its line.
            var arguments = list.Items.ToList();
            var tail = list.Tail;
            while (tail is Expr.List rest)
            {
                arguments.AddRange(rest.Items);
                tail = rest.Tail;
            }

            if (tail is not null || arguments is not [
                var metadata, var level, var message,
                Expr.List { Tail: null, Items: [Expr.Variable name, var operand] }]
                || name.Name != key.Name || !TryFoldSourceConstant(metadata, out var origin)
                || !TryFoldSourceConstant(level, out var severity) || !TryFoldSourceConstant(message, out var format))
            {
                return null;
            }

            var invoke = apply with { Module = module.Name, Function = method.Name, Arguments = arguments };
            if (!TryResolveOrdinaryCallTarget(invoke, out _))
            {
                return null;
            }

            Expr.Call? conversion = null;
            Term? constant = null;
            if (prepare)
            {
                if (operand is not Expr.Call { Arguments: [var literal, Expr.Variable input] } call
                    || input.Name != value.Name || !TryFoldSourceConstant(literal, out var first)
                    || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return null;
                }

                conversion = call;
                constant = first;
            }
            else if (operand is not Expr.Variable supplied || supplied.Name != value.Name)
            {
                return null;
            }

            return new(
                decision,
                allow,
                invoke,
                origin,
                severity,
                format,
                conversion,
                constant
            );
        }

        private bool TryEmitSharedNestedListChoice(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable flag] }],
                        Tail: Pattern.Variable rest
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable argument] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom tag },
                                Pattern.List { Tail: null, Items: [Pattern.List { Tail: null, Items: [Pattern.Variable single] }] }]
                            }],
                            Body: var one
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom same },
                                Pattern.List
                                {
                                    Tail: Pattern.Variable others, Items: [Pattern.List { Tail: null, Items: [Pattern.Variable name] }]
                                }]
                            }],
                            Body: Expr.Sequence { Items: [var notice, var many] }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom again },
                                Pattern.List { Tail: Pattern.Variable unused, Items: [Pattern.Variable malformed] }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                var report,
                                Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable retry] } retryCall]
                            }
                        },
                        {
                            Guard: null, Patterns: [var fallback],
                            Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } advance
                        }]
                    }
                },
                { Guard: null, Patterns: [var nil], Body: var end }]
                || !DistinctBindings(
                    key,
                    flag,
                    rest,
                    single
                )
                || !DistinctBindings(
                    key,
                    flag,
                    rest,
                    name
                )
                || !DistinctBindings(
                    key,
                    flag,
                    rest,
                    malformed
                )
                || !IsWildcard(others) && !DistinctBindings(
                    key,
                    flag,
                    rest,
                    name,
                    others
                )
                || !IsWildcard(unused) && !DistinctBindings(
                    key,
                    flag,
                    rest,
                    malformed,
                    unused
                )
                || !tag.Equals(same) || !tag.Equals(again) || argument.Name != key.Name || !IsWildcard(fallback)
                || retry.Name != rest.Name || next.Name != rest.Name || retryCall.Function != function.Name
                || advance.Function != function.Name || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(end, out var empty)
                || !entries.TryGetValue((function.Name, 1), out int entry)
                || !TryResolveOrdinaryCallTarget(read, out _)
                || ReadConvertedMapTail(one, single, flag) is not { } direct
                || ReadConvertedMapTail(many, name, flag) is not { } multiple
                || ReadEnabledPairCall(
                    notice,
                    key,
                    name,
                    false
                ) is not { } warning
                || ReadEnabledPairCall(
                    report,
                    key,
                    malformed,
                    true
                ) is not { } error)
            {
                return false;
            }

            // Prove the list is proper and its head is always a pair.
            // Only the two validated tail calls can forward a variable.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (_, call) =>
            {
                if (ReferenceEquals(call, retryCall) || ReferenceEquals(call, advance))
                {
                    return true;
                }

                if (!TryFoldSourceConstant(call.Arguments[0], out var input))
                {
                    return false;
                }

                while (input is Cons { Head: TupleTerm { Items.Count: 2 } } pair)
                {
                    seeded = true;
                    input = pair.Tail;
                }

                return input is Nil;
            }
            ) || !seeded)
            {
                return false;
            }

            int extra = Label();
            int warn = Label();
            int convert = Label();
            int invalid = Label();
            int describe = Label();
            int resume = Label();
            int done = Label();
            int warningFailure = Label();
            int errorFailure = Label();
            const int slots = 5;
            const int singleton = 0;
            const int group = 1;
            const int savedFlag = 2;
            const int savedKey = 3;
            const int tail = 4;
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, savedFlag);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                tail
            );
            Project(0, savedKey);
            Project(1, savedFlag);
            ReloadOutgoingY(savedKey, 0);
            var at = EmitBranchCall(read, location);
            owner.EmitRecordTest(
                resume,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitNonemptyList(0, resume);
            owner.EmitListParts(
                0,
                YRegisterTag,
                group,
                XRegisterTag,
                0
            );
            owner.Op(IsNonemptyList, LabelTag, invalid);
            owner.Operand(YRegisterTag, group);
            owner.Op(GetList, YRegisterTag, group);
            owner.Operand(YRegisterTag, singleton);
            owner.Operand(XRegisterTag, 1);
            owner.EmitNilTest(XRegisterTag, 1, invalid);
            owner.EmitNilTest(XRegisterTag, 0, extra);

            // Straight-line success can move the flag into the highest
            // dead slot. After a conditional effect, trim only the dead prefix.
            ReloadOutgoingY(singleton, 0);
            owner.MoveRegister(
                YRegisterTag,
                savedFlag,
                YRegisterTag,
                tail
            );
            EmitTail(direct, tail, at);
            Mark(extra);
            EmitEnabled(
                warning,
                warn,
                convert,
                warningFailure
            );
            Mark(convert);
            ReloadOutgoingY(singleton, 0);
            EmitTail(multiple, savedFlag, CallLocation(warning.Allow, at));
            Mark(invalid);
            EmitEnabled(
                error,
                describe,
                resume,
                errorFailure
            );
            Mark(resume);
            ReloadOutgoingY(tail, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, slots);
            Mark(done);
            owner.EmitLiteralReturn(empty);
            EmitBooleanCaseFailure(warningFailure, CaseSourceLocation(warning.Decision));
            EmitBooleanCaseFailure(errorFailure, CaseSourceLocation(error.Decision));

            return true;

            void Project(int index, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, slot);
            }

            void EmitTail(ConvertedMapTail result, int removed, BeamSourceLocation previous)
            {
                owner.Op(TrimFrame, BeamWire.UnsignedTag, removed);
                owner.Operand(BeamWire.UnsignedTag, slots - removed);
                var line = EmitBranchCall(result.Conversion, previous);
                EmitCallArgumentConstructions(result.Fields, -1);
                EmitBranchTail(result.Tail, slots - removed, line);
            }

            void EmitEnabled(
                EnabledPairCall branch,
                int enabled,
                int disabled,
                int bad
            )
            {
                bool prepare = branch.Prepare is not null;
                owner.EmitConstant(branch.Allow.Arguments[1], 1);
                owner.InitStackSlot(prepare ? savedFlag : tail);
                owner.EmitConstant(branch.Allow.Arguments[0], 0);
                var line = EmitBranchCall(branch.Allow, at);
                owner.EmitAtomSelection(
                    0,
                    bad,
                    ErlangBooleanAtoms.False,
                    disabled,
                    ErlangBooleanAtoms.True,
                    enabled
                );
                Mark(enabled);
                if (branch.Prepare is { } operation)
                {
                    ReloadOutgoingY(group, 1);
                    owner.InitStackSlot(group);
                    owner.EmitConstant(branch.Constant!, 0);
                    line = EmitBranchCall(operation, line);
                    EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, savedKey), 0, 3);
                }
                else
                {
                    // The earlier singleton test proves [Name] is already
                    // available as the original first group.
                    EmitOwnedRecordHeap(ConsHeapWords, 0);
                    owner.Op(PutList, YRegisterTag, savedKey);
                    owner.Operand(YRegisterTag, group);
                    owner.Operand(XRegisterTag, 3);
                }

                owner.EmitConstant(branch.Level, 1);
                owner.EmitConstant(branch.Message, 2);
                if (prepare)
                {
                    owner.InitStackSlot(savedKey);
                }
                else
                {
                    EmitFrameInitialization(savedKey, savedKey + 1, group);
                }

                owner.EmitConstant(branch.Metadata, 0);
                EmitBranchCall(branch.Invoke, line);
            }
        }

        private readonly record struct ConstructionOperand(int Tag, int Register, Term? Literal = null);

        private sealed record ArgumentConstruction(
            int Register,
            bool IsTuple,
            ConstructionOperand[] Operands,
            int? MapLive
        )
        {
            internal int HeapWords => MapLive.HasValue ? 0 : IsTuple ? Operands.Length + 1 : ConsHeapWords;
        }

        private sealed record CallArgumentConstructions(
            List<ArgumentConstruction> Constructions,
            List<(int Destination, int Source)> Loads,
            List<(int Destination, Term Value)> Constants,
            List<(int Destination, int Source)> Moves,
            int Live
        )
        {
            internal int? SelfRegister { get; init; }
            internal int? MapSourceSlot { get; init; }
        }

        private (EntryCall Call, CallArgumentConstructions Arguments)? ReadConstructedSelectorCall(
            Expr.Call selector,
            string[] parameters
        )
        {
            if (owner.ResolvesErlangBif(selector) || !TryResolveOrdinaryCallTarget(selector, out string? module)
                || !selector.Arguments.Where((argument, index) => index < parameters.Length
                    && argument is Expr.Variable { Name: not VariableScopeNames.Wildcard } input
                    && input.Name == parameters[index]).Any())
            {
                return null;
            }

            var inputs = parameters.Select((name, register) => (name, register))
                .Where(input => input.name != VariableScopeNames.Wildcard)
                .ToDictionary(input => input.name, input => input.register, StringComparer.Ordinal);
            if (ReadCallArgumentConstructions(
                selector.Arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: inputs
            ) is not { Moves.Count: 0, Loads.Count: 0, Constructions.Count: >= 2 } plan)
            {
                return null;
            }

            return (new EntryCall(
                selector,
                module,
                [],
                []
            ), plan);
        }

        private static CallArgumentConstructions? ReadCallArgumentConstructions(
            IReadOnlyList<Expr> arguments,
            int result,
            IReadOnlyDictionary<string, int> saved,
            string? registerValue = null,
            IReadOnlyDictionary<string, int>? inputs = null,
            IReadOnlyList<(string Name, Expr Value)>? bindings = null,
            bool allowMap = false,
            bool preserveX0 = false,
            bool stageConsOperands = false,
            Func<Expr.Call, bool>? isSelf = null,
            Expr.Map? savedMapUpdate = null,
            IReadOnlyCollection<int>? reservedRegisters = null,
            Expr.Call? priorResult = null,
            bool allowMovesOnly = false
        )
        {
            var namedReads = inputs is null ? null : (bindings?.Select(binding => binding.Value) ?? []).Concat(arguments)
                .SelectMany(LocalFunctionEntries.Walk).OfType<Expr.Variable>()
                .GroupBy(variable => variable.Name).ToDictionary(group => group.Key, group => group.Count());
            var inputReads = inputs?.Where(input => namedReads!.ContainsKey(input.Key)).GroupBy(input => input.Value)
                .ToDictionary(group => group.Key, group => group.Sum(input => namedReads![input.Key]));
            if (priorResult is not null && inputReads is not null)
            {
                inputReads[0] = 1;
            }

            if (preserveX0 && inputReads is not null)
            {
                // Keep the previous result live through the heap check and every constructor.
                inputReads[0] = inputReads.GetValueOrDefault(0) + 1;
            }

            if (reservedRegisters is not null)
            {
                if (inputReads is null)
                {
                    return null;
                }

                foreach (int register in reservedRegisters)
                {
                    inputReads[register] = inputReads.GetValueOrDefault(register) + 1;
                }
            }

            var locals = bindings is null ? null : new Dictionary<string, ConstructionOperand>(StringComparer.Ordinal);
            var occupied = inputReads is null ? new HashSet<int> { 0 } : inputReads.Keys.ToHashSet();
            var plan = new CallArgumentConstructions(
                [],
                [],
                [],
                [],
                inputReads is null ? 1 : occupied.DefaultIfEmpty(-1).Max() + 1
            );
            foreach (var (name, value) in bindings ?? [])
            {
                if (!namedReads!.TryGetValue(name, out int reads))
                {
                    continue;
                }

                if (Read(value, -1) is not { Tag: XRegisterTag } operand)
                {
                    return null;
                }

                locals!.Add(name, operand);
                inputReads![operand.Register] = reads;
            }

            for (int index = 0; index < arguments.Count; index++)
            {
                if (index == result)
                {
                    continue;
                }

                if (Read(arguments[index], index) is not { } operand)
                {
                    return null;
                }

                if (operand.Literal is { } literal)
                {
                    plan.Constants.Add((index, literal));
                }
                else if (operand.Tag == YRegisterTag)
                {
                    plan.Loads.Add((index, operand.Register));
                }
                else if (operand.Register != index)
                {
                    plan.Moves.Add((index, operand.Register));
                }
            }

            int mapIndex = plan.Constructions.FindIndex(construction => construction.MapLive.HasValue);
            if (mapIndex >= 0)
            {
                // The map runs its own heap check. Allocate preceding tuples and cons cells before it.
                if (mapIndex != plan.Constructions.Count - 1)
                {
                    return null;
                }

                int live = plan.Constructions[mapIndex].MapLive!.Value;
                var initialized = plan.Constructions.Take(mapIndex).Select(construction => construction.Register).ToHashSet();
                for (int register = plan.Live; register < live; register++)
                {
                    if (!initialized.Contains(register))
                    {
                        return null;
                    }
                }
            }

            return plan.Constructions.Count == 0 && !allowMovesOnly ? null : plan;

            ConstructionOperand? Read(Expr expression, int destination)
            {
                if (ReferenceEquals(expression, priorResult))
                {
                    return new ConstructionOperand(XRegisterTag, 0);
                }

                if (expression is Expr.RecordConstruction record)
                {
                    expression = RecordExpressions.Create(record);
                }

                if (AttributeLiteral.TryNormalizeConstant(expression, out Term literal))
                {
                    return new ConstructionOperand(0, 0, literal);
                }

                if (expression is Expr.Variable variable && saved.TryGetValue(variable.Name, out int slot))
                {
                    return new ConstructionOperand(YRegisterTag, slot);
                }

                if (expression is Expr.Variable input && input.Name == registerValue)
                {
                    return new ConstructionOperand(XRegisterTag, 0);
                }

                if (expression is Expr.Variable register && inputs?.TryGetValue(register.Name, out int source) == true)
                {
                    return new ConstructionOperand(XRegisterTag, source);
                }

                if (expression is Expr.Variable bound && locals?.TryGetValue(bound.Name, out var operand) == true)
                {
                    return operand;
                }

                if (expression is Expr.Call bif && isSelf?.Invoke(bif) == true)
                {
                    // Only the first non-constant producer may be staged. Its result
                    // is defined after the heap check and is not an incoming GC root.
                    if (inputs is null || plan.SelfRegister.HasValue || plan.Constructions.Count != 0)
                    {
                        return null;
                    }

                    int selfRegister = 0;
                    while (occupied.Contains(selfRegister))
                    {
                        selfRegister++;
                    }

                    if (selfRegister >= FirstReservedXRegister)
                    {
                        return null;
                    }

                    occupied.Add(selfRegister);
                    plan = plan with { SelfRegister = selfRegister };

                    return new ConstructionOperand(XRegisterTag, selfRegister);
                }

                if (savedMapUpdate is not null && ReadExternalFunctionLiteral(expression) is { } external)
                {
                    return new ConstructionOperand(0, 0, external);
                }

                if (expression is Expr.Map map
                    && (allowMap && map.Base is null || ReferenceEquals(map, savedMapUpdate)))
                {
                    if (map.Base is not null)
                    {
                        if (map.Base is not Expr.Variable mapInput || !saved.TryGetValue(mapInput.Name, out int sourceSlot))
                        {
                            return null;
                        }

                        plan = plan with { MapSourceSlot = sourceSlot };
                    }

                    var fields = new SortedDictionary<Term, ConstructionOperand>(
                        Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right, exact: true)));
                    foreach (MapField field in map.Fields)
                    {
                        if (field.Exact || !AttributeLiteral.TryNormalizeConstant(field.Key, out Term key)
                            || Read(field.Value, -1) is not { } value || !fields.TryAdd(key, value))
                        {
                            return null;
                        }
                    }

                    int live = occupied.DefaultIfEmpty(-1).Max() + 1;

                    return Add(
                        destination,
                        false,
                        fields.SelectMany(field => new[] { new ConstructionOperand(0, 0, field.Key), field.Value }).ToArray(),
                        live
                    );
                }

                if (expression is not (Expr.Tuple or Expr.List))
                {
                    return null;
                }

                if (expression is Expr.Tuple tuple)
                {
                    return ReadTupleFields(tuple) is { } fields ? Add(destination, true, fields) : null;
                }

                var list = (Expr.List)expression;
                if (stageConsOperands)
                {
                    return ReadStagedList(list, 0, destination);
                }

                if (Read(list.Tail ?? new Expr.Literal(Nil.Value), list.Items.Count == 0 ? destination : -1) is not { } tail)
                {
                    return null;
                }

                for (int head = list.Items.Count - 1; head >= 0; head--)
                {
                    if (Read(list.Items[head], -1) is not { } item)
                    {
                        return null;
                    }

                    if (item.Literal is { } value && tail.Literal is { } suffix)
                    {
                        tail = new ConstructionOperand(0, 0, new Cons(value, suffix));
                    }
                    else if (Add(head == 0 ? destination : -1, false, [item, tail]) is { } cons)
                    {
                        tail = cons;
                    }
                    else
                    {
                        return null;
                    }
                }

                return tail;
            }

            ConstructionOperand[]? ReadTupleFields(Expr.Tuple tuple)
            {
                var fields = new ConstructionOperand[tuple.Items.Count];
                for (int field = 0; field < fields.Length; field++)
                {
                    if (Read(tuple.Items[field], -1) is not { } value)
                    {
                        return null;
                    }

                    fields[field] = value;
                }

                return fields;
            }

            ConstructionOperand? ReadStagedList(Expr.List list, int index, int destination)
            {
                if (index == list.Items.Count)
                {
                    return Read(list.Tail ?? new Expr.Literal(Nil.Value), destination);
                }

                // Core evaluates head expressions before the suffix, then
                // materializes the cons cells in reverse order. A staged
                // self/0 must stay live until its own cons is constructed.
                ConstructionOperand[]? fields = null;
                ConstructionOperand? operand = null;
                if (isSelf is not null && list.Items[index] is Expr.Variable or Expr.Call)
                {
                    if (Read(list.Items[index], -1) is not { } headValue)
                    {
                        return null;
                    }

                    operand = headValue;
                }
                else if (list.Items[index] is not Expr.Tuple head)
                {
                    return null;
                }
                else if (AttributeLiteral.TryNormalizeConstant(head, out Term literal))
                {
                    operand = new ConstructionOperand(0, 0, literal);
                }
                else if (ReadTupleFields(head) is not { } prepared)
                {
                    return null;
                }
                else
                {
                    fields = prepared;
                }

                if (ReadStagedList(list, index + 1, -1) is not { } tail)
                {
                    return null;
                }

                operand ??= Add(-1, true, fields!);
                if (operand is not { } item)
                {
                    return null;
                }

                return item.Literal is { } value && tail.Literal is { } suffix
                    ? new ConstructionOperand(0, 0, new Cons(value, suffix))
                    : Add(destination, false, [item, tail]);
            }

            ConstructionOperand? Add(
                int destination,
                bool tuple,
                ConstructionOperand[] operands,
                int? mapLive = null
            )
            {
                foreach (var operand in operands)
                {
                    if (operand.Tag == XRegisterTag)
                    {
                        if (inputReads?.TryGetValue(operand.Register, out int reads) == true && reads > 0)
                        {
                            inputReads[operand.Register] = --reads;
                            if (reads > 0)
                            {
                                continue;
                            }
                        }

                        occupied.Remove(operand.Register);
                    }
                }

                if (destination < 0 || inputs is not null && occupied.Contains(destination))
                {
                    destination = registerValue is null && inputs is null ? 1 : 0;
                    while (occupied.Contains(destination))
                    {
                        destination++;
                    }
                }

                if (destination >= FirstReservedXRegister || !occupied.Add(destination))
                {
                    return null;
                }

                plan.Constructions.Add(new ArgumentConstruction(
                    destination,
                    tuple,
                    operands,
                    mapLive
                ));

                return new ConstructionOperand(XRegisterTag, destination);
            }
        }

        private void EmitCallArgumentConstructions(
            CallArgumentConstructions plan,
            int result,
            int[]? stackSlots = null,
            bool heapChecked = false,
            int? spillSlot = null,
            Action? afterConstruction = null,
            int? finalMapSlot = null,
            Expr.Call? immediate = null
        )
        {
            int heapWords = plan.Constructions.Sum(item => item.HeapWords);
            if (!heapChecked && heapWords > 0)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, heapWords);
                owner.Operand(BeamWire.UnsignedTag, plan.Live);
            }

            if (plan.SelfRegister is int selfRegister)
            {
                if (immediate is null)
                {
                    EmitReceiverSelf(selfRegister);
                }
                else
                {
                    EmitNullaryValue(immediate, selfRegister);
                }
            }

            foreach (var construction in plan.Constructions)
            {
                if (construction.MapLive is int live)
                {
                    int? destination = ReferenceEquals(construction, plan.Constructions[^1]) ? finalMapSlot : null;
                    EmitMapInstruction(
                        exact: false,
                        failure: 0,
                        source: plan.MapSourceSlot is int saved ? StackSlot(saved) : null,
                        live: live,
                        count: construction.Operands.Length / 2,
                        destination: destination ?? construction.Register,
                        destinationTag: destination.HasValue ? YRegisterTag : XRegisterTag,
                        sourceTag: plan.MapSourceSlot.HasValue ? YRegisterTag : XRegisterTag
                    );
                }
                else if (construction.IsTuple)
                {
                    owner.EmitTupleHeader(XRegisterTag, construction.Operands.Length, construction.Register);
                }
                else
                {
                    owner.instructions.WriteByte(PutList);
                }

                foreach (var operand in construction.Operands)
                {
                    if (operand.Literal is { } literal)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        owner.Operand(operand.Tag, operand.Tag == YRegisterTag ? StackSlot(operand.Register) : operand.Register);
                    }
                }

                if (!construction.IsTuple && !construction.MapLive.HasValue)
                {
                    owner.Operand(XRegisterTag, construction.Register);
                }
            }

            afterConstruction?.Invoke();

            if (spillSlot is int slot)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    slot
                );
            }

            if (result > 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    result
                );
            }

            var loads = stackSlots is null ? plan.Loads
                : plan.Loads.Select(move => (move.Destination, StackSlot(move.Source))).ToList();
            owner.EmitOrderedTailMoves(plan.Moves, plan.Constants, loads);

            int StackSlot(int slot) => stackSlots is null ? slot : stackSlots[slot];
        }
    }
}
