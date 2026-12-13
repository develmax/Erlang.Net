using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRecordArithmeticPaths(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitComputedRecordPair(function, failure) || TryEmitProvenRecordChoice(function, failure);
        }

        private bool TryEmitComputedRecordPair(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable calculated,
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } compute
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable adjusted,
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable operand] } adjust
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable updated,
                            Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable source,
                                Fields: [{ Value: Expr.Variable earlier } first, { Value: Expr.Variable later } second]
                            } update
                        },
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable result] } finish]
                    }
                },
                {
                    Guard: { } guard, Patterns: [Pattern.Tuple { Items: [Pattern.Variable unwrapped, Pattern.Literal { Value: Atom marker }] }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recur
                }]
                || !TryReadPatternAlias(alias, out var record, out var shape) || shape is not Pattern.Tuple tuple
                || !ReadRecordColumns(tuple, out Atom tag, out var fields) || fields.Length != compute.Arguments.Count + 1
                || fields.Any(field => field.Value is not Erlang.Pattern.Variable)
                || !DistinctBindings([record, calculated, adjusted, updated, .. fields.Select(field => (Pattern.Variable)field.Value)])
                || !DistinctBindings(unwrapped) || next.Name != unwrapped.Name || recur.Function != function.Name
                || owner.ReadRecordTest(guard) is not { Value: Expr.Variable checkedInput } check
                || checkedInput.Name != unwrapped.Name || !tag.Equals(check.Name) || check.Arity != tuple.Items.Count
                || update.Name != tag.Name || update.Arity != tuple.Items.Count || record.Name != source.Name
                || first.Index != fields[0].Index || second.Index != fields[^1].Index || ((Pattern.Variable)fields[^1].Value).Name != operand.Name
                || earlier.Name != calculated.Name || later.Name != adjusted.Name || result.Name != updated.Name
                || !entries.TryGetValue((finish.Function, 1), out int tail)
                || !localFunctions.TryGetValue((compute.Function, compute.Arguments.Count), out var arithmetic)
                || !localFunctions.TryGetValue((adjust.Function, 1), out var adjustment)
                || owner.IsDeclaredNative((arithmetic.Name, arithmetic.Arity)) || owner.IsDeclaredNative((adjustment.Name, adjustment.Arity))
                || ReadArithmeticClamp(arithmetic) is not { } clamp || ReadIdentityArithmetic(adjustment) is null)
            {
                return false;
            }

            for (int index = 0; index < compute.Arguments.Count; index++)
            {
                if (compute.Arguments[index] is not Expr.Variable input || input.Name != ((Pattern.Variable)fields[index].Value).Name)
                {
                    return false;
                }
            }

            int main = Label();
            int wrapped = Label();
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                wrapped,
                tuple.Items.Count,
                main,
                failure
            );
            Mark(main);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, tag.Name, failure);

            // The tagged input dominates both the final projection and the update. Keep it in one slot.
            EmitBranchFrame(1, 1);
            owner.EmitTuplePart(0, fields[0].Index, 0);
            for (int index = 1; index < compute.Arguments.Count; index++)
            {
                EmitSavedTuplePart(
                    1,
                    fields[index].Index,
                    XRegisterTag,
                    index
                );
            }

            var at = EmitBranchCall(compute, location);
            EmitSavedTuplePart(
                1,
                fields[^1].Index,
                XRegisterTag,
                1
            );
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(adjust, at);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            owner.Op(UpdateRecord, AtomTag, owner.Intern(RecordCopyHint));
            owner.Operand(BeamWire.UnsignedTag, update.Arity);
            owner.EmitTypedRegister(1, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, update.Fields.Count * 2);
            owner.Operand(BeamWire.UnsignedTag, first.Index + 1);
            owner.EmitTypedRegister(
                0,
                NumberTypeBits,
                lower: (long)clamp.Minimum.Value,
                registerTag: YRegisterTag
            );
            owner.Operand(BeamWire.UnsignedTag, second.Index + 1);
            owner.EmitTypedRegister(0, AtomTypeBits | IntegerTypeBits);
            EmitTailLocal(owner.LocalCallTarget(finish.Function, 1, tail), 1, 2);

            Mark(wrapped);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                tag,
                tuple.Items.Count
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(2, marker.Name, failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(recur, location);

            return true;
        }

        private bool TryEmitProvenRecordChoice(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.Clauses is not [
                { Guard: null, Body: Expr.Tuple { Items: [Expr.Variable a, Expr.Variable initial] } },
                { Guard: null, Body: Expr.Tuple { Items: [Expr.Variable b, Expr.Tuple { Items: [Expr.Variable nested, Expr.Literal marker] }] } },
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                            Function: AutoImportNames.IsInteger, Arguments: [Expr.Variable tested]
                        } test,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Variable checkedValue, Right: Expr.Literal { Value: Integer threshold }
                        }
                    },
                    Body: Expr.Tuple { Items: [Expr.Variable c, Expr.Variable unchanged] }
                },
                { Guard: null, Body: Expr.Tuple { Items: [Expr.Variable d, Expr.Literal fallback] } }]
                || !owner.ResolvesErlangBif(test) || threshold.Value < long.MinValue || threshold.Value >= long.MaxValue)
            {
                return false;
            }

            var heads = new List<(Atom Name, int Width, int Projection, int Selector, Pattern Key)>();
            string[] fields = [a.Name, b.Name, c.Name, d.Name];
            string[] aliases = [initial.Name, nested.Name, unchanged.Name];
            for (int index = 0; index < function.Clauses.Count; index++)
            {
                if (function.Clauses[index].Patterns is not [AliasPattern alias]
                    || !TryReadPatternAlias(alias, out var record, out var pattern) || pattern is not Pattern.Tuple tuple
                    || !ReadRecordColumns(tuple, out var tag, out var columns)
                    || columns is not [(var projection, Pattern.Variable field), (var selector, var key)]
                    || !DistinctBindings(record, field) || field.Name != fields[index]
                    || index < aliases.Length && record.Name != aliases[index]
                    || key is Pattern.Variable variable && !DistinctBindings(record, field, variable))
                {
                    return false;
                }

                heads.Add((tag, tuple.Items.Count, projection, selector, key));
            }

            var common = heads[0];
            if (heads.Any(head => !common.Name.Equals(head.Name) || head.Width != common.Width
                || head.Projection != common.Projection || head.Selector != common.Selector)
                || heads[0].Key is not Pattern.Literal { Value: Atom direct }
                || heads[1].Key is not Pattern.Literal { Value: Atom wrapped }
                || direct.Equals(wrapped)
                || heads[2].Key is not Pattern.Variable count || count.Name != tested.Name || count.Name != checkedValue.Name
                || heads[3].Key is not Pattern.Literal { Value: Integer exact } || exact.Value > threshold.Value
                || !HasGuardedRecordCallers(function, common.Name, common.Width))
            {
                return false;
            }

            int wrap = Label();
            int numeric = Label();
            int shared = Label();
            int literal = Label();
            owner.EmitTuplePart(0, common.Projection, 1);
            owner.EmitTuplePart(0, common.Selector, 2);
            EmitAtomMatrixSelection(
                2,
                numeric,
                new[] { (Key: direct, Target: shared), (Key: wrapped, Target: wrap) }
                    .OrderBy(arm => arm.Key, Comparer<Atom>.Create(CompareAtoms))
            );
            Mark(wrap);
            EmitOwnedRecordHeap(6, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            EmitPairReturn(null);

            Mark(numeric);
            owner.Op(IsInteger, LabelTag, literal);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsGreaterOrEqual, LabelTag, literal);
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.LiteralOperand(Term.I((long)threshold.Value + 1));
            Mark(shared);
            EmitOwnedRecordHeap(3, 2);
            EmitPairReturn(null);

            Mark(literal);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(exact);
            EmitOwnedRecordHeap(3, 2);
            EmitPairReturn(fallback.Value);

            return true;

            void EmitPairReturn(Term? replacement)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                if (replacement is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(replacement);
                }

                owner.instructions.WriteByte(Return);
            }
        }

        private bool HasGuardedRecordCallers(FunctionDefinition function, Atom tag, int width)
        {
            var signature = (function.Name, function.Arity);
            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            if (owner.exportedFunctions.Contains(signature) || sites.Indirect.Contains(signature)
                || !sites.Direct.TryGetValue(signature, out var calls) || calls.Count == 0)
            {
                return false;
            }

            foreach (var site in calls)
            {
                if (site.InNestedScope)
                {
                    return false;
                }

                Expr argument = site.Call.Arguments[0];
                if (argument is Expr.Variable variable)
                {
                    if (site.Clause.Guard is { } guard
                        && owner.ReadRecordTest(guard) is { Value: Expr.Variable tested } check
                        && tested.Name == variable.Name && check.Name.Equals(tag) && check.Arity == width)
                    {
                        continue;
                    }

                    if (FindPriorAtomBinding(site, variable.Name) is not { } binding)
                    {
                        return false;
                    }

                    argument = binding;
                }

                // Only normal returns of an actual record construction or checked update supply this edge.
                if (argument is Expr.RecordConstruction record && record.Definition.Name == tag.Name
                    && record.Definition.Fields.Count + 1 == width)
                {
                    continue;
                }

                if (argument is not Expr.RecordUpdate update || update.Name != tag.Name || update.Arity != width)
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryEmitSharedPatternResults(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return TryEmitCheckedPrefixRetry(function, failure)
                || TryEmitSharedRecordHead(function, failure)
                || TryEmitClosedRecordListUpdate(function, failure)
                || TryEmitClosedBooleanTupleResult(function);
        }

        private bool TryEmitCheckedPrefixRetry(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: var absent },
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Literal delimiter], Tail: Pattern.Variable rest }],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selector,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Pattern.List { Items.Count: > 0, Tail: Pattern.Variable suffix } prefix],
                            Body: var success
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable otherwise],
                            Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable retry] } recur
                        }]
                    }
                },
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable skipped], Tail: Pattern.Variable tail }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } advance
                }]
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(absent, out var empty)
                || !TryFoldSourceConstant(success, out var result)
                || rest.Name == VariableScopeNames.Wildcard || rest.Name != selector.Name || rest.Name != retry.Name
                || suffix.Name == rest.Name || otherwise.Name == rest.Name
                || skipped.Name == tail.Name || tail.Name == VariableScopeNames.Wildcard || next.Name != tail.Name
                || prefix.Items.Any(item => item is not Erlang.Pattern.Literal)
                || recur.Function != function.Name || advance.Function != function.Name
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            // X0 is the retry argument. Prefix tests can consume X2, but no
            // failed comparison may skip an additional input element.
            int resume = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            CompareHead(delimiter.Value);
            int source = 0;
            for (int i = 0; i < prefix.Items.Count; i++)
            {
                owner.EmitNonemptyList(source, resume);
                if (i == prefix.Items.Count - 1)
                {
                    owner.Op(GetHead, XRegisterTag, source);
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.EmitListParts(
                        source,
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    source = 2;
                }

                CompareHead(((Pattern.Literal)prefix.Items[i]).Value);
            }

            owner.EmitLiteralReturn(result);
            Mark(resume);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, null);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(empty);

            return true;

            void CompareHead(Term literal)
            {
                owner.Op(ExactEqualTest, LabelTag, resume);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(literal);
            }
        }

        private bool TryEmitSharedRecordHead(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Tuple first], Tail: Pattern.Variable unused }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input] } select,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal test], Body: var accepted },
                        { Guard: null, Patterns: [Pattern.Variable fallback], Body: var rejected }]
                    }
                },
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Tuple second], Tail: Pattern.Variable rest }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [var constant, Expr.List { Items: [Expr.Variable supplied], Tail: null }] } effect,
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recur]
                    }
                }]
                || !ReadRecordColumns(first, out var tag, out var columns)
                || columns is not [(var keyIndex, Pattern.Literal key), (var valueIndex, Pattern.Variable value)]
                || !ReadRecordColumns(second, out var same, out var others)
                || others is not [(var observed, Pattern.Variable other)] || observed != keyIndex
                || first.Items.Count != second.Items.Count || !tag.Equals(same)
                || value.Name == unused.Name || input.Name != value.Name || fallback.Name == unused.Name && !IsWildcard(fallback)
                || fallback.Name == value.Name || !DistinctBindings(other, rest) || supplied.Name != other.Name
                || next.Name != rest.Name || recur.Function != function.Name || !entries.TryGetValue((function.Name, 1), out int entry)
                || !TryResolveOrdinaryCallTarget(select, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryFoldSourceConstant(constant, out var argument)
                || !TryFoldSourceConstant(accepted, out var yes) || !TryFoldSourceConstant(rejected, out var no))
            {
                return false;
            }

            int alternative = Label();
            int skip = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                tag,
                first.Items.Count
            );
            owner.EmitTuplePart(1, keyIndex, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key.Value);
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, valueIndex, 0);
            EmitBranchCall(select, location);
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(test.Value);
            owner.EmitConstant(yes, 0);
            owner.EmitFrameReturn();
            Mark(alternative);
            owner.EmitConstant(no, 0);
            owner.EmitFrameReturn();

            // Only the mismatching key reaches the effect. The list shape,
            // tuple tag and key have already been established above.
            Mark(skip);
            EmitFrameAllocation(3, 1, ConsHeapWords);
            SaveOutgoingX(2, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(argument, 0);
            EmitBranchCall(effect, location);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, 1);

            return true;
        }

        private bool TryEmitClosedRecordListUpdate(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom unchanged }, Pattern.Variable list],
                    Body: Expr.Variable returned
                },
                {
                    Guard: null, Patterns: [
                        Pattern.Variable mode,
                        Pattern.List { Items: [AliasPattern head], Tail: Pattern.Variable rest }],
                    Body: Expr.List
                    {
                        Items: [Expr.RecordUpdate { Value: Expr.Variable source, Fields.Count: >= 2 } update],
                        Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable forwarded, Expr.Variable next]
                        } recur
                    }
                },
                { Guard: null, Patterns: [Pattern.Variable _, var nil], Body: var absent }]
                || list.Name == VariableScopeNames.Wildcard || list.Name != returned.Name
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(absent, out var end)
                || !TryReadPatternAlias(head, out var record, out var shape)
                || shape is not Pattern.Tuple tuple || !ReadRecordColumns(tuple, out var tag, out var columns)
                || columns is not [(var testIndex, Pattern.Literal test), (var fieldIndex, Pattern.Variable field)]
                || !DistinctBindings(
                    mode,
                    record,
                    rest,
                    field
                ) || source.Name != record.Name
                || forwarded.Name != mode.Name || next.Name != rest.Name || recur.Function != function.Name
                || update.Arity != tuple.Items.Count || update.Name != tag.Name
                || update.Fields.Select(item => item.Index).Distinct().Count() != update.Fields.Count
                || ReadAlternativeMode(function, recur, unchanged) is not { } selected)
            {
                return false;
            }

            var changes = new List<(int Index, int Tag, int Source, Term? Literal)>();
            bool projected = false;
            foreach (var change in update.Fields.OrderBy(item => item.Index))
            {
                if (change.Value is Expr.Variable input && input.Name == field.Name)
                {
                    changes.Add((change.Index, XRegisterTag, 1, null));
                    projected = true;
                }
                else if (TryFoldSourceConstant(change.Value, out var literal))
                {
                    changes.Add((change.Index, 0, 0, literal));
                }
                else
                {
                    return false;
                }
            }

            if (!projected)
            {
                return false;
            }

            int transform = Label();
            int empty = Label();
            int restore = Label();
            owner.Op(ExactEqualTest, LabelTag, transform);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(unchanged);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            // The other mode is a singleton. Reuse X0 for the record, but
            // preserve X1 until all tests that can raise function_clause pass.
            Mark(transform);
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                restore,
                XRegisterTag,
                0,
                tag,
                update.Arity
            );
            owner.EmitTuplePart(0, testIndex, 3);
            owner.Op(ExactEqualTest, LabelTag, restore);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(test.Value);
            EmitFrameAllocation(3, 1, update.Arity + 1);
            EmitFrameInitialization(0, 1);
            owner.EmitTuplePart(0, fieldIndex, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                0,
                0,
                changes.ToArray(),
                targetTag: YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(selected, 0);
            EmitBranchCall(recur, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, restore);
            owner.EmitLiteralReturn(end);
            Mark(restore);
            owner.EmitConstant(selected, 0);
            JumpTo(failure);

            return true;
        }

        private Atom? ReadAlternativeMode(FunctionDefinition function, Expr.Call recur, Atom unchanged)
        {
            var values = new HashSet<Atom>();
            if (!HasOnlyLocalCalls(function, function.Arity, (_, call) =>
                ReferenceEquals(call, recur) || CollectModes(call.Arguments[0]))
                || values.Count != 2 || !values.Remove(unchanged))
            {
                return null;
            }

            return values.Single();

            bool CollectModes(Expr input)
            {
                if (input is not Expr.Call { Module: null, DynamicRemote: false } producer)
                {
                    return CollectReturnedAtoms(input, values);
                }

                var signature = (producer.Function, producer.Arguments.Count);
                if (!localFunctions.TryGetValue(signature, out var definition) || owner.IsDeclaredNative(signature)
                    || definition.IsInlineFailure)
                {
                    return false;
                }

                // Tail recursion contributes no new result values. All other
                // normal exits must independently provide finite atom sets.
                foreach (var clause in definition.Clauses)
                {
                    var body = clause.Body;
                    if (body is Expr.Sequence { Items.Count: > 0 } sequence)
                    {
                        body = sequence.Items[^1];
                    }

                    if (body is Expr.Call { Module: null, DynamicRemote: false } loop
                        && (loop.Function, loop.Arguments.Count) == signature)
                    {
                        continue;
                    }

                    if (!CollectReturnedAtoms(body, values))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private bool TryEmitClosedBooleanTupleResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } read,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } },
                                Pattern.Variable a, Pattern.Variable b]
                            }],
                            Body: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable left, Expr.Variable right, Expr.Variable data]
                            } tail
                        },
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Pattern.Variable c, Pattern.Variable d]
                            }],
                            Body: Expr.List
                            {
                                Items: [
                                    Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } build,
                                    Expr.Variable saved],
                                Tail: null
                            }
                        }]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(a, b) || !DistinctBindings(c, d)
                || a.Name != left.Name || b.Name != right.Name || c.Name != first.Name || d.Name != second.Name
                || saved.Name != data.Name || saved.Name == VariableScopeNames.Wildcard
                || !TryResolveOrdinaryCallTarget(tail, out _) || !TryResolveOrdinaryCallTarget(build, out _))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(input => input.Name).ToArray();
            int slot = Array.IndexOf(parameters, saved.Name);
            if (slot < 0 || parameters.Contains(a.Name) || parameters.Contains(b.Name)
                || parameters.Contains(c.Name) || parameters.Contains(d.Name)
                || ReadEntryCall(read, parameters) is not { Module: null } producer
                || !ReturnsBooleanTriple(read))
            {
                return false;
            }

            // All normal exits of the local producer return the same shape.
            // The final projection kills X0, leaving X1 for the boolean test.
            int alternative = Label();
            EmitFrameAllocation(Math.Max(slot + 1, EntryCallLiveCount(producer, parameters)), 1);
            SaveOutgoingX(slot, 0);
            EmitEntryCall(producer);
            var at = CallLocation(read, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            PassFields();
            EmitBranchCall(build, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.EmitFrameReturn(1);
            Mark(alternative);
            PassFields();
            ReloadOutgoingY(0, 2);
            EmitBranchTail(tail, 1, at);

            return true;

            void PassFields()
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
            }
        }

        private bool ReturnsBooleanTriple(Expr.Call read)
        {
            var signature = (read.Function, read.Arguments.Count);
            if (!localFunctions.TryGetValue(signature, out var definition)
                || owner.IsDeclaredNative(signature) || definition.IsInlineFailure)
            {
                return false;
            }

            bool hasExit = false;
            foreach (var branch in definition.Clauses)
            {
                var body = branch.Body;
                if (body is Expr.Sequence { Items.Count: > 0 } sequence)
                {
                    body = sequence.Items[^1];
                }

                if (body is Expr.Call { Module: null, DynamicRemote: false } self
                    && (self.Function, self.Arguments.Count) == signature)
                {
                    continue;
                }

                if (body is not Expr.Tuple { Items: [var flag, _, _] }
                    || !IsBooleanResult(flag) && !IsExhaustiveLocalBooleanSelector(flag))
                {
                    return false;
                }

                hasExit = true;
            }

            return hasExit;
        }

        private bool TryEmitOwnedRecordChoice(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || !entries.TryGetValue(signature, out int entry)
                || function.Clauses is not [var readClause, var constantClause, var callbackClause]
                || ReadOwnedRecordTail(function.Name, readClause) is not { } checkedTail
                || ReadOwnedRecordTail(function.Name, constantClause) is not { } directTail
                || checkedTail.Read is not { } read || directTail.Read is not null
                || checkedTail.Tag.Name == directTail.Tag.Name
                || checkedTail.Update.Name != directTail.Update.Name || checkedTail.Update.Arity != directTail.Update.Arity
                || checkedTail.Update.Fields[0].Index != directTail.Update.Fields[0].Index
                || ReadOwnedRecordCallback(callbackClause, directTail.Update) is not { } callback
                || !ProveOwnedRecordInput(function, checkedTail, directTail))
            {
                return false;
            }

            int directLabel = Label();
            int readLabel = Label();
            int callbackLabel = Label();
            int retainLabel = Label();
            int recordFailure = Label();
            int matchFailure = Label();

            owner.EmitTupleCheck(0, 2, callbackLabel);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            bool readFirst = TermOrder.Compare(checkedTail.Tag, directTail.Tag, exact: true) < 0;
            if (readFirst)
            {
                owner.EmitAtomSelection(
                    2,
                    callbackLabel,
                    checkedTail.Tag.Name,
                    readLabel,
                    directTail.Tag.Name,
                    directLabel
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    2,
                    callbackLabel,
                    directTail.Tag.Name,
                    directLabel,
                    checkedTail.Tag.Name,
                    readLabel
                );
            }

            int arity = checkedTail.Update.Arity;
            int field = checkedTail.Update.Fields[0].Index;
            Mark(directLabel);
            EmitOwnedRecordHeap(arity + 1, 4);
            EmitOwnedRecordUpdate(
                arity,
                XRegisterTag,
                1,
                1,
                [(field, XRegisterTag, 3, null)]
            );
            owner.EmitConstant(directTail.Constant!, 0);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);

            Mark(readLabel);
            EmitFrameAllocation(4, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(read.Call, location);
            Call(read.Call.Module, read.Call.Function, 1);
            EmitDetailRecordTest(
                0,
                2,
                read.Tag,
                matchFailure
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                read.Member.Arity,
                Term.A(read.Member.Name),
                recordFailure
            );
            EmitOwnedRecordHeap(arity + 4, 1);
            EmitOwnedRecordUpdate(
                arity,
                YRegisterTag,
                1,
                1,
                [(field, YRegisterTag, 0, null)]
            );
            owner.EmitTuplePart(0, read.Member.Index, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(read.ResultTag.Name)), (XRegisterTag, 0));
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 2);

            Mark(callbackLabel);
            EmitFrameAllocation(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.EmitTuplePart(1, field, 1);
            owner.EmitTuplePart(
                0,
                callback.ModuleIndex,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                callback.FunctionIndex,
                2,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                callback.ValueIndex,
                3,
                YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.EmitCallLine(callback.Call, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 3);
            owner.Op(ExactEqualTest, LabelTag, retainLabel);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(callback.Key);
            EmitOwnedRecordHeap(arity + 1, 0);
            owner.EmitTuplePart(
                0,
                callback.ResetIndex,
                0,
                YRegisterTag
            );
            EmitOwnedRecordUpdate(
                arity,
                YRegisterTag,
                0,
                0,
                [(field, 0, 0, callback.ResetFile), (callback.ValueIndex, XRegisterTag, 0, null)]
            );
            owner.EmitFrameReturn(2);

            Mark(retainLabel);
            EmitOwnedRecordHeap(arity + 1, 1);
            EmitOwnedRecordUpdate(
                arity,
                YRegisterTag,
                0,
                0,
                [(callback.ValueIndex, XRegisterTag, 0, null)]
            );
            owner.EmitFrameReturn(2);

            Mark(recordFailure);
            owner.EmitLine(read.Member.SourceLine == 0 ? location : new(read.Member.PreprocessorFile, read.Member.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 0);
            Mark(matchFailure);
            owner.EmitLine(CallLocation(read.Call, location));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private static OwnedRecordTail? ReadOwnedRecordTail(string function, Clause clause)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable payload] }, Pattern.Variable state]
                }
                || !DistinctBindings(payload, state))
            {
                return null;
            }

            Expr.Call? read = null;
            Pattern.Variable? saved = null;
            Atom? readTag = null;
            Expr body = clause.Body;
            if (body is Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom matchTag }, Pattern.Variable binding] },
                        Value: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable input] } call
                    },
                        var tail
                    ]
                }
                && input.Name == payload.Name && DistinctBindings(payload, state, binding))
            {
                read = call;
                saved = binding;
                readTag = matchTag;
                body = tail;
            }

            if (body is not Expr.Call
                {
                    Module: null,
                    DynamicRemote: false,
                    Arguments: [var key, Expr.RecordUpdate { Value: Expr.Variable source, Fields: [var field] } update]
                } recur
                || recur.Function != function || source.Name != state.Name
                || field.Value is not Expr.Variable replacement || replacement.Name != payload.Name
                || update.Arity >= RecordUpdateArityLimit)
            {
                return null;
            }

            if (read is null && AttributeLiteral.TryNormalizeConstant(key, out Term literal))
            {
                return new(
                    tag,
                    recur,
                    update,
                    literal,
                    null
                );
            }

            if (read is null || key is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom resultTag }, Expr.RecordAccess { Value: Expr.Variable record } member]
                }
                || record.Name != saved!.Name)
            {
                return null;
            }

            return new(
                tag,
                recur,
                update,
                null,
                new(
                    read,
                    readTag!,
                    member,
                    resultTag
                )
            );
        }

        private static OwnedRecordCallback? ReadOwnedRecordCallback(Clause clause, Expr.RecordUpdate state)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Variable eventArg, AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable newValue,
                            Value: Expr.Call
                            {
                                DynamicRemote: true,
                                Arguments:
                                    [
                                        Expr.Variable module, Expr.Variable function,
                                        Expr.List { Items: [Expr.Variable value, Expr.Variable file, Expr.Variable input], Tail: null }
                                    ]
                            } call
                        },
                            Expr.Case
                        {
                            Value: Expr.Variable key,
                            Clauses:
                                [
                                { Guard: null, Patterns: [var resetPattern], Body: Expr.RecordUpdate reset },
                                {
                                    Guard: null,
                                    Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                                    Body: Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable retained,
                                        Fields: [var retainField]
                                    } retain
                                }
                                ]
                        }
                        ]
                    }
                }
                || !TryReadPatternAlias(alias, out var saved, out var pattern)
                || pattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple
                || tag.Name != state.Name || tuple.Items.Count != state.Arity
                || !DistinctBindings(saved, eventArg, newValue)
                || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(tuple.Items.Skip(1).Cast<Pattern.Variable>()
                    .Where(variable => variable.Name != VariableScopeNames.Wildcard)
                    .Concat([saved, eventArg, newValue]).ToArray())
                || input.Name != eventArg.Name || key.Name != eventArg.Name
                || reset.Value is not Expr.Variable resetSource || resetSource.Name != saved.Name || retained.Name != saved.Name
                || reset.Name != state.Name || reset.Arity != state.Arity || retain.Name != state.Name || retain.Arity != state.Arity
                || reset.Fields.Count != 2 || retainField.Value is not Expr.Variable result || result.Name != newValue.Name
                || resetPattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom resetTag }, Pattern.Literal { Value: Integer resetCode }] })
            {
                return null;
            }

            int fileIndex = FindField(file);
            int moduleIndex = FindField(module);
            int functionIndex = FindField(function);
            int valueIndex = FindField(value);
            var resetFile = reset.Fields.SingleOrDefault(field => field.Index == fileIndex);
            var resetValue = reset.Fields.SingleOrDefault(field => field.Index == valueIndex);
            if (fileIndex != state.Fields[0].Index || moduleIndex <= fileIndex || functionIndex <= moduleIndex
                || valueIndex <= functionIndex || retainField.Index != valueIndex
                || resetFile is null || resetValue?.Value is not Expr.Variable resetBinding
                || !AttributeLiteral.TryNormalizeConstant(resetFile.Value, out Term resetTerm)
                || FindField(resetBinding) is not (>= 1 and var resetIndex) || resetIndex == valueIndex
                || resetIndex == fileIndex || resetIndex == moduleIndex || resetIndex == functionIndex)
            {
                return null;
            }

            return new(
                call,
                new TupleTerm([resetTag, resetCode]),
                moduleIndex,
                functionIndex,
                valueIndex,
                resetIndex,
                resetTerm
            );

            int FindField(Expr.Variable binding) => Array.FindIndex(tuple.Items.ToArray(),
                item => item is Pattern.Variable variable && variable.Name == binding.Name);
        }

        private bool ProveOwnedRecordInput(FunctionDefinition function, OwnedRecordTail first, OwnedRecordTail second)
        {
            var signature = (function.Name, function.Arity);
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature))
            {
                return false;
            }

            var witnesses = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance) { first.Call, second.Call };
            bool seeded = false;
            foreach (var caller in localFunctions.Values)
            {
                foreach (var expression in OwnedRecordExpressions(caller))
                {
                    if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                    {
                        return false;
                    }

                    if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                        || (call.Function, call.Arguments.Count) != signature || witnesses.Contains(call))
                    {
                        continue;
                    }

                    if (!CreatesOwnedRecord(call.Arguments[1], first.Update)
                        && !ReadOwnedRecordReceive(caller, call, first.Update))
                    {
                        return false;
                    }

                    seeded = true;
                }
            }

            return seeded;
        }

        private bool ReadOwnedRecordReceive(FunctionDefinition caller, Expr.Call step, Expr.RecordUpdate state)
        {
            var signature = (caller.Name, caller.Arity);
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || caller.Clauses is not
                [
                    {
                        Guard: null, Patterns: [Pattern.Variable initial], Body: Expr.Receive
                        {
                            Clauses:
                            [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable payload] }],
                                Body: Expr.Sequence
                                {
                                    Items:
                                        [
                                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call actualStep },
                                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recur
                                        ]
                                }
                            },
                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom }] }
                            ],
                            Timeout: null,
                            After: null
                        }
                    }
                ]
                || !DistinctBindings(initial, payload, result) || recur.Function != caller.Name || next.Name != result.Name
                || !ReferenceEquals(step, actualStep)
                || step.Arguments[1] is not Expr.Variable carried || carried.Name != initial.Name)
            {
                return false;
            }

            bool seeded = false;
            foreach (var expression in localFunctions.Values.SelectMany(OwnedRecordExpressions))
            {
                if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                {
                    return false;
                }

                if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                    || (call.Function, call.Arguments.Count) != signature || ReferenceEquals(call, recur))
                {
                    continue;
                }

                if (!CreatesOwnedRecord(call.Arguments[0], state))
                {
                    return false;
                }

                seeded = true;
            }

            return seeded;
        }

        private static IEnumerable<Expr> OwnedRecordExpressions(FunctionDefinition source) =>
            LocalFunctionEntries.ClauseExpressions(source.Clauses).SelectMany(LocalFunctionEntries.Walk);

        private bool CreatesOwnedRecord(Expr value, Expr.RecordUpdate state)
        {
            if (value is Expr.Call { Module: null, DynamicRemote: false } call
                && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                && !owner.IsDeclaredNative((call.Function, call.Arguments.Count)))
            {
                return target.Clauses.Count != 0 && target.Clauses.All(clause => IsStateConstruction(clause.Body));
            }

            return IsStateConstruction(value);

            bool IsStateConstruction(Expr expr) => expr is Expr.RecordConstruction record
                && record.Definition.Name == state.Name && record.Definition.Fields.Count + 1 == state.Arity;
        }

        private void EmitOwnedRecordHeap(int words, int live)
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, words);
            owner.Operand(BeamWire.UnsignedTag, live);
        }

        private void EmitOwnedRecordUpdate(
            int arity,
            int tag,
            int source,
            int target,
            (int Index, int Tag, int Source, Term? Literal)[] fields,
            int targetTag = XRegisterTag
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern(fields.Length == 1 ? "reuse" : "copy"));
            owner.Operand(BeamWire.UnsignedTag, arity);
            owner.EmitTypedRegister(source, TupleTypeBits, registerTag: tag);
            owner.Operand(targetTag, target);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Length * 2);
            foreach (var field in fields)
            {
                owner.Operand(BeamWire.UnsignedTag, field.Index + 1);
                if (field.Literal is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(field.Tag, field.Source);
                }
            }
        }

        private sealed record OwnedRecordTail(
            Atom Tag,
            Expr.Call Call,
            Expr.RecordUpdate Update,
            Term? Constant,
            OwnedRecordRead? Read
        );

        private sealed record OwnedRecordRead(
            Expr.Call Call,
            Atom Tag,
            Expr.RecordAccess Member,
            Atom ResultTag
        );

        private sealed record OwnedRecordCallback(
            Expr.Call Call,
            Term Key,
            int ModuleIndex,
            int FunctionIndex,
            int ValueIndex,
            int ResetIndex,
            Term ResetFile
        );
    }
}
