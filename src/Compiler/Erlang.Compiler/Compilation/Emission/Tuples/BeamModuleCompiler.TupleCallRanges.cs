using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRecursiveTupleDecisions(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitNestedAliasAlternatives(function) || TryEmitReportedListMap(function) || TryEmitReportedCallbackPair(function),
                2 => TryEmitMappedRecordResult(function) || TryEmitStrictRecordMap(function)
                    || TryEmitSplitPrepend(function) || TryEmitMinimumCase(function)
                    || TryEmitMinimumSearch(function),
                4 => TryEmitMinimumSearch(function),
                _ => false
            };
        }

        private static bool ReadOnlyField(Pattern.Tuple tuple, out int position, out Atom tag)
        {
            position = -1;
            if (!HasTupleTag(tuple, out tag))
            {
                return false;
            }

            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (!IsWildcard(tuple.Items[index]))
                {
                    if (position >= 0)
                    {
                        return false;
                    }
                    position = index;
                }
            }

            return position >= 0;
        }

        private bool TryEmitNestedAliasAlternatives(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable original], Body: Expr.Variable identity
                } || original.Name != identity.Name || original.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            var groups = new Dictionary<Atom, (EntryCall Tail, int Field)>();
            Atom? common = null;
            int outerWidth = 0;
            int sharedField = 0;
            int innerWidth = 0;
            foreach (Clause clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [AliasPattern alias], Body: Expr.Call
                        {
                            Arguments: [var value, Expr.Variable ownerValue]
                        } call
                    } || !TryReadPatternAlias(alias, out var root, out var pattern) || ownerValue.Name != root.Name
                    || pattern is not Pattern.Tuple outer || !ReadOnlyField(outer, out int field, out var tag)
                    || !TryResolveOrdinaryCallTarget(call, out var module)
                    || common is not null && (!common.Equals(tag) || outerWidth != outer.Items.Count || sharedField != field))
                {
                    return false;
                }
                common = tag;
                outerWidth = outer.Items.Count;
                sharedField = field;
                int index;
                Atom key;
                int width;
                if (outer.Items[field] is AliasPattern nested && TryReadPatternAlias(nested, out var item, out var shape)
                    && shape is Pattern.Tuple tuple && HasTupleTag(tuple, out key)
                    && tuple.Items.Skip(1).All(IsWildcard) && DistinctBindings(root, item)
                    && value is Expr.List { Items: [Expr.Variable head], Tail: null } && head.Name == item.Name)
                {
                    index = -1;
                    width = tuple.Items.Count;
                }
                else if (outer.Items[field] is Pattern.Tuple projected && ReadOnlyField(projected, out index, out key)
                    && projected.Items[index] is Pattern.Variable input && DistinctBindings(root, input)
                    && value is Expr.Variable variable && variable.Name == input.Name)
                {
                    width = projected.Items.Count;
                }
                else
                {
                    return false;
                }

                if (innerWidth != 0 && innerWidth != width || !groups.TryAdd(key, (new EntryCall(
                    call,
                    module,
                    [],
                    []
                ), index)))
                {
                    return false;
                }
                innerWidth = width;
            }
            if (common is null)
            {
                return false;
            }

            var table = groups.OrderByDescending(pair => pair.Key, AtomDispatchOrder)
                .Select(pair => (pair.Key, Target: Label(), pair.Value.Tail, pair.Value.Field)).ToArray();
            int fallback = Label();
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                common,
                outerWidth
            );
            owner.EmitTuplePart(0, sharedField, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                innerWidth,
                fallback
            );
            owner.EmitTuplePart(1, 0, 2);
            EmitAtomMatrixSelection(2, fallback, table.Reverse().Select(row => (row.Key, row.Target)));
            foreach (var row in table)
            {
                Mark(row.Target);
                if (row.Field < 0)
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 2);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                }
                else
                {
                    owner.EmitTuplePart(1, row.Field, 1);
                }
                owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
                EmitRegisterTailCall(row.Tail);
            }
            Mark(fallback);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record ReportedMap(
            Atom Tag,
            int Arity,
            int Field,
            int Width,
            Expr.FunctionReference Reference,
            int Entry,
            EntryCall Map,
            Expr.Call Recur,
            EntryCall Report,
            Term Message
        );

        private ReportedMap? ReadReportedMap(FunctionDefinition function)
        {
            if (function.Arity != 1 || owner.IsDeclaredNative((function.Name, 1)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [AliasPattern alias, Pattern.Variable input] }],
                        Tail: Pattern.Variable tail
                    }],
                    Body: Expr.Try
                    {
                        After: null,
                        Body: Expr.Call { Arguments: [Expr.FunctionReference reference, Expr.Variable argument] } map,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Variable result],
                                Body: Expr.List
                                {
                                    Items: [Expr.Tuple { Items: [Expr.Variable name, Expr.Variable returned] }],
                                    Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest] } recur
                                }
                            }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [
                                Pattern.Variable kind, Pattern.Variable reason, Pattern.Variable trace
                            ]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Call { Arguments: [var message, Expr.List { Tail: null } values] } report,
                                Expr.Call
                                    {
                                        Module: ErlangModuleNames.Module, Function: ErlangRaiseBifNames.Raise,
                                        DynamicRemote: false, Arguments: [Expr.Variable cls, Expr.Variable why, Expr.Variable stack]
                                    }
                            ]
                                }
                            }]
                    }
                },
                { Guard: null, Patterns: [var empty], Body: var done }
            ] || !IsEmptyListPattern(empty) || !IsNilExpression(done)
                || !TryReadPatternAlias(alias, out var key, out var shape) || shape is not Pattern.Tuple outer
                || !ReadOnlyField(outer, out int field, out var tag) || outer.Items[field] is not Pattern.Tuple args
                || args.Items.Count < 2 || args.Items.Count != values.Items.Count || args.Items.Count + 4 >= FirstReservedXRegister
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !TryResolveOrdinaryCallTarget(map, out var mapModule) || !TryResolveOrdinaryCallTarget(report, out var reportModule)
                || recur.Function != function.Name || rest.Name != tail.Name || name.Name != key.Name
                || returned.Name != result.Name || argument.Name != input.Name
                || kind.Name != cls.Name || reason.Name != why.Name || trace.Name != stack.Name
                || !AttributeLiteral.TryNormalizeConstant(message, out Term format))
            {
                return null;
            }

            // No intervening expression observes the raw exception or any of the three handler bindings.
            var fields = args.Items.OfType<Pattern.Variable>().ToArray();
            if (fields.Length != args.Items.Count || !DistinctBindings([key, input, tail, result, kind, reason, trace, .. fields])
                || !values.Items.SequenceEqual(fields.Select(item => (Expr)new Expr.Variable(item.Name))))
            {
                return null;
            }

            return new(
                tag,
                outer.Items.Count,
                field,
                fields.Length,
                reference,
                entry,
                new EntryCall(
                    map,
                    mapModule,
                    [],
                    []
                ),
                recur,
                new EntryCall(
                    report,
                    reportModule,
                    [],
                    []
                ),
                format
            );
        }

        private bool TryEmitReportedCallbackPair(FunctionDefinition function)
        {
            if (function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [AliasPattern alias, Pattern.Variable input] }],
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0,
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Call { Arguments: [Expr.Literal slot, Expr.Literal initial] } before,
                        Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Variable result, var ignored] },
                                Value: Expr.Call
                                {
                                    Arguments: [
                                Expr.FunctionReference first, Expr.FunctionReference second,
                                Expr.RecordConstruction { Wildcard: null } record, Expr.Variable argument
                            ]
                                } fold
                            },
                        Expr.Call { Arguments: [Expr.Literal cleanup] } after,
                        Expr.Tuple { Items: [Expr.Variable retained, Expr.Variable returned] }
                    ]
                        },
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [
                        Pattern.Variable kind, Pattern.Variable reason, Pattern.Variable trace
                    ]
                                }], Body: Expr.Sequence
                                {
                                    Items: [
                        Expr.Call { Arguments: [var message, Expr.List { Tail: null } values] } report,
                        Expr.Call
                                    {
                                        Module: ErlangModuleNames.Module, Function: ErlangRaiseBifNames.Raise,
                                        DynamicRemote: false, Arguments: var raised
                                    }
                    ]
                                }
                            }]
                    }
                }] || !TryReadPatternAlias(alias, out var key, out var shape) || shape is not Pattern.Tuple outer
                || !ReadOnlyField(outer, out int field, out var tag) || outer.Items[field] is not Pattern.Tuple args
                || args.Items.Count < 2 || args.Items.Count + 5 >= FirstReservedXRegister
                || !IsWildcard(ignored) || input.Name != argument.Name || returned.Name != result.Name || retained.Name != key.Name
                || !MatchesVariables(
                    raised,
                    kind,
                    reason,
                    trace
                ) || !TryFoldSourceConstant(message, out var format)
                || !entries.TryGetValue((first.Name, first.Arity), out int firstEntry)
                || !entries.TryGetValue((second.Name, second.Arity), out int secondEntry)
                || !TryResolveOrdinaryCallTarget(before, out _) || !TryResolveOrdinaryCallTarget(after, out _)
                || !TryResolveOrdinaryCallTarget(fold, out _) || !TryResolveOrdinaryCallTarget(report, out var module))
            {
                return false;
            }

            var fields = args.Items.OfType<Pattern.Variable>().ToArray();
            if (fields.Length != args.Items.Count || !DistinctBindings([key, input, result, kind, reason, trace, .. fields])
                || !MatchesVariables(values.Items, fields))
            {
                return false;
            }

            var items = RecordExpressions.Create(record).Items;
            var literals = new Term?[items.Count];
            Expr.Call? create = null;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is Expr.Call { Arguments.Count: 0 } call && create is null && TryResolveOrdinaryCallTarget(call, out _))
                {
                    create = call;
                }
                else if (TryFoldSourceConstant(items[i], out var literal))
                {
                    literals[i] = literal;
                }
                else
                {
                    return false;
                }
            }
            if (create is null)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int handler = Label();
            int bad = Label();
            int keySlot = fields.Length + 2;
            int carrier = keySlot + 1;
            int token = carrier + 1;
            int size = token + 1;
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                failure
            );
            owner.EmitTuplePart(0, 0, 1);
            // Both fields are live at the protected frame entry. Preserve
            // their common projection group through guard scheduling.
            owner.frameEntryTupleReads.Add((failure + 1, 0, 1, 2));
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                tag,
                outer.Items.Count
            );
            owner.EmitTuplePart(1, field, 3);
            EmitTupleShapeTest(
                XRegisterTag,
                3,
                fields.Length,
                failure
            );

            // The try tag does not protect entry pattern failures. Keep the
            // reporting fields separate from the two temporary fun roots.
            EmitFrameAllocation(4, size);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, keySlot);
            SaveOutgoingX(2, carrier);
            for (int i = 0; i < fields.Length; i++)
            {
                owner.EmitTuplePart(
                    3,
                    i,
                    keySlot - i - 1,
                    XRegisterTag,
                    YRegisterTag
                );
            }
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(initial.Value, 1);
            owner.EmitConstant(slot.Value, 0);
            var at = EmitBranchCall(before, location);
            owner.EmitClosureAllocation(0, 0, 2);
            owner.EmitDeclaredFunctionReference(
                first,
                firstEntry,
                1,
                YRegisterTag
            );
            owner.EmitDeclaredFunctionReference(
                second,
                secondEntry,
                0,
                YRegisterTag
            );
            at = EmitBranchCall(create, at);
            EmitOwnedRecordHeap(items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, items.Count, 2);
            foreach (var literal in literals)
            {
                if (literal is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(literal);
                }
            }

            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(carrier, 3);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([0, 1, carrier]);
            at = EmitBranchCall(fold, at);
            SaveOutgoingX(0, carrier);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                bad
            );
            owner.EmitConstant(cleanup.Value, 0);
            EmitBranchCall(after, at);
            owner.Op(TryEnd, YRegisterTag, token);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTuplePart(
                carrier,
                0,
                0,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, keySlot);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(size);

            Mark(handler);
            EmitReportAndReraise(
                keySlot,
                2,
                format,
                new EntryCall(
                    report,
                    module,
                    [],
                    []
                )
            );
            Mark(bad);
            owner.EmitLine(CallLocation(fold, location));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private void EmitReportAndReraise(
            int key,
            int start,
            Term message,
            EntryCall report
        )
        {
            int width = key - start;
            int tail = key + 1;
            int token = tail + 1;
            int size = token + 1;
            owner.Op(TryCase, YRegisterTag, token);
            EmitOwnedRecordHeap(width * ConsHeapWords, 3);
            for (int i = 0; i < 3; i++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    i,
                    YRegisterTag,
                    key + i
                );
            }
            for (int slot = start; slot < key; slot++)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), slot == start ? null : 0, slot == key - 1 ? 1 : 0);
            }
            EmitFrameInitialization(start, key);
            owner.EmitConstant(message, 0);
            EmitEntryCall(report);
            owner.EmitOrderedTailMoves([], [], [(0, key), (1, tail), (2, token)]);
            owner.instructions.WriteByte(RawRaise);
            owner.EmitFrameReturn(size);
        }

        private bool TryEmitReportedListMap(FunctionDefinition function)
        {
            if (ReadReportedMap(function) is not { } plan)
            {
                return false;
            }

            int fail = owner.nextLabel - 2;
            int handler = Label();
            int empty = Label();
            int key = plan.Width + 1;
            int tail = key + 1;
            int token = tail + 1;
            int size = token + 1;
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                fail
            );
            owner.EmitTuplePart(1, 0, 3);
            owner.EmitRecordTest(
                fail,
                XRegisterTag,
                3,
                plan.Tag,
                plan.Arity
            );
            owner.EmitTuplePart(3, plan.Field, 4);
            EmitTupleShapeTest(
                XRegisterTag,
                4,
                plan.Width,
                fail
            );
            EmitGeneralFrame(5, size - 1, size);
            owner.MoveRegister(
                XRegisterTag,
                3,
                YRegisterTag,
                key
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                tail
            );
            for (int i = 0; i < plan.Width; i++)
            {
                EmitRangeProjection(4, i, plan.Width - i);
            }
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            owner.EmitClosureAllocation(0, 2, 1);
            owner.EmitDeclaredFunctionReference(plan.Reference, plan.Entry, 0);
            owner.EmitTuplePart(1, 1, 1);
            EmitEntryCall(plan.Map);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.Op(TryEnd, YRegisterTag, token);

            owner.MoveToX0(YRegisterTag, tail);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                token
            );
            owner.MoveRegister(
                YRegisterTag,
                key,
                YRegisterTag,
                tail
            );
            EmitRangeTrim(size - 2, 2);
            owner.EmitCallLine(plan.Recur, CallLocation(plan.Map.Call, location));
            Call(null, plan.Recur.Function, 1);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);

            Mark(handler);
            EmitReportAndReraise(
                key,
                1,
                plan.Message,
                plan.Report
            );
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, fail);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitMappedRecordResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Pattern.Variable unused], Body: var body
                }] || !TryReadPatternAlias(alias, out var binding, out var shape)
                || shape is not Pattern.Tuple tuple || !ReadOnlyField(tuple, out int field, out var tag)
                || tuple.Items[field] is not Pattern.Variable input || !DistinctBindings(binding, input)
                || unused.Name == binding.Name || unused.Name == input.Name
                || ReadEntryRecordCall(body) is not { } plan
                || plan.Update.Value is not Expr.Variable root || root.Name != binding.Name || plan.Update.Name != tag.Name
                || plan.Update.Arity != tuple.Items.Count || plan.Update.Fields[0].Index != field
                || plan.Call is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable argument] }
                || argument.Name != input.Name || !localFunctions.TryGetValue((plan.Call.Function, 1), out var mapper)
                || ReadReportedMap(mapper) is null
                || body is Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Variable result }, _] }
                    && (result.Name == binding.Name || result.Name == input.Name || result.Name == unused.Name))
            {
                return false;
            }
            var wrapper = new Term[plan.Tuple.Items.Count - 1];
            for (int i = 0; i < wrapper.Length; i++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(plan.Tuple.Items[i], out wrapper[i]))
                {
                    return false;
                }
            }

            owner.EmitRecordTest(
                owner.nextLabel - 2,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(0, field, 0);
            EmitEntryCall(new EntryCall(
                plan.Call,
                null,
                [],
                []
            ));
            EmitOwnedRecordHeap(tuple.Items.Count + plan.Tuple.Items.Count + 2, 1);
            EmitTypedReplacement(
                tuple.Items.Count,
                field,
                0,
                XRegisterTag,
                0,
                ProperListTypeBits
            );
            EmitRecordUpdateWrapper(wrapper);
            owner.EmitFrameReturn(1);

            return true;
        }

        private void EmitTypedReplacement(
            int width,
            int index,
            int source,
            int tag,
            int target,
            int type,
            (int Index, int Saved)? previous = null
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern(previous is null && width < RecordUpdateArityLimit ? "reuse" : "copy"));
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.EmitTypedRegister(source, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(tag, target);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, previous is null ? 2 : 4);
            if (previous is { } other)
            {
                owner.Operand(BeamWire.UnsignedTag, other.Index + 1);
                owner.Operand(YRegisterTag, other.Saved);
            }
            owner.Operand(BeamWire.UnsignedTag, index + 1);
            owner.EmitTypedRegister(0, type);
        }


        private sealed record MinimumSearch(
            Atom Sentinel,
            Integer Start,
            Atom RowTag,
            int RowWidth,
            int RowField,
            Expr.Call Scan,
            Atom TestTag,
            int TestWidth,
            int TestField,
            Expr.Binary Increment,
            Expr.Call Advance,
            Expr.Call Stop,
            Expr.Call Found,
            Expr.Call Empty
        );

        private MinimumSearch? ReadMinimumSearch(FunctionDefinition root)
        {
            if (root.Arity != 2 || owner.IsDeclaredNative((root.Name, 2)) || root.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [var any], Tail: { } suffix }, Pattern.Literal { Value: Integer best }],
                    Body: Expr.Literal { Value: Integer shortcut }
                },
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Tuple record], Tail: Pattern.Variable rows }, Pattern.Variable current
                    ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable items, Expr.Variable more, Expr.Literal { Value: Integer start }, Expr.Variable limit
                    ]
                    } scan
                },
                { Guard: null, Patterns: [var empty, Pattern.Variable value], Body: Expr.Variable result }
            ] || !IsWildcard(any) || !IsWildcard(suffix) || !IsEmptyListPattern(empty)
                || value.Name == VariableScopeNames.Wildcard || value.Name != result.Name
                || !best.Equals(start) || !shortcut.Equals(start) || start.Value < 1 || start.Value >= long.MaxValue
                || !ReadOnlyField(record, out int rowField, out var rowTag) || record.Items[rowField] is not Pattern.Variable cells
                || !DistinctBindings(rows, current, cells) || items.Name != cells.Name || more.Name != rows.Name || limit.Name != current.Name
                || owner.IsDeclaredNative((scan.Function, 4)) || !localFunctions.TryGetValue((scan.Function, 4), out var loop)
                || loop.Clauses is not [
                {
                    Guard: null, Patterns: [var ignored, Pattern.Variable rest, Pattern.Variable left, Pattern.Variable right],
                    Body: Expr.Call stop
                },
                {
                    Guard: null, Patterns: [
                            Pattern.List { Items: [Pattern.Tuple test], Tail: { } unusedTail },
                            Pattern.Variable continuation, Pattern.Variable number, var unset
                        ], Body: Expr.Call found
                },
                {
                    Guard: null, Patterns: [
                            Pattern.List { Items: [var skip], Tail: Pattern.Variable next },
                            Pattern.Variable remaining, Pattern.Variable index, Pattern.Variable threshold
                        ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable tail, Expr.Variable restRows, Expr.Binary increment, Expr.Variable bound
                        ]
                    } advance
                },
                {
                    Guard: null, Patterns: [var nil, Pattern.Variable pending, var unusedIndex, Pattern.Variable previous],
                    Body: Expr.Call finish
                }
                ] || !IsWildcard(ignored) || !DistinctBindings(rest, left) || left.Name != right.Name || !Returns(stop, rest, left)
                || !IsWildcard(unusedTail) || !IsWildcard(unset) || !DistinctBindings(continuation, number)
                || !Returns(found, continuation, number) || !ReadOnlyField(test, out int field, out var testTag)
                || test.Items[field] is not Pattern.List { Items: [var hd], Tail: { } tl } || !IsWildcard(hd) || !IsWildcard(tl)
                || !IsWildcard(skip) || !DistinctBindings(
                    next,
                    remaining,
                    index,
                    threshold
                ) || !IsPositiveIncrement(increment, index.Name)
                || advance.Function != loop.Name || tail.Name != next.Name || restRows.Name != remaining.Name || bound.Name != threshold.Name
                || !IsEmptyListPattern(nil) || !IsWildcard(unusedIndex) || !DistinctBindings(pending, previous)
                || !Returns(finish, pending, previous))
            {
                return null;
            }

            // Only the sentinel and positive counter values can reach the outer accumulator.
            // The scanner is entered after excluding the start value and only increments its own cursor.
            Atom? sentinel = null;
            if (!HasOnlyLocalCalls(loop, 4, (_, call) => ReferenceEquals(call, scan) || ReferenceEquals(call, advance))
                || !HasOnlyLocalCalls(
                    root,
                    2,
                    (_, call) =>
                    ReferenceEquals(call, stop) || ReferenceEquals(call, found) || ReferenceEquals(call, finish)
                    || call.Arguments[1] is Expr.Literal { Value: Atom seed } && (sentinel ??= seed).Equals(seed)
                )
                || sentinel is null)
            {
                return null;
            }

            return new(
                sentinel,
                start,
                rowTag,
                record.Items.Count,
                rowField,
                scan,
                testTag,
                test.Items.Count,
                field,
                increment,
                advance,
                stop,
                found,
                finish
            );

            bool Returns(Expr.Call call, Pattern.Variable first, Pattern.Variable second) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b] }
                && call.Function == root.Name && a.Name == first.Name && b.Name == second.Name;
        }

        private bool TryEmitMinimumSearch(FunctionDefinition function)
        {
            FunctionDefinition root = function;
            if (function.Arity == 4)
            {
                if (function.Clauses is not [{ Body: Expr.Call { Module: null, Arguments.Count: 2 } step }, ..]
                    || !localFunctions.TryGetValue((step.Function, 2), out var outer))
                {
                    return false;
                }
                root = outer;
            }
            if (ReadMinimumSearch(root) is not { } plan || function.Arity == 4 && plan.Scan.Function != function.Name)
            {
                return false;
            }

            long lower = (long)plan.Start.Value;
            int fail = owner.nextLabel - 2;
            if (function.Arity == 2)
            {
                int next = Label();
                int done = Label();
                owner.EmitNonemptyList(0, done);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.EmitTypedRegister(1, AtomTypeBits | IntegerTypeBits, lower: lower);
                owner.LiteralOperand(plan.Start);
                owner.EmitLiteralReturn(plan.Start);
                Mark(next);
                owner.EmitRecordTest(
                    fail,
                    XRegisterTag,
                    2,
                    plan.RowTag,
                    plan.RowWidth
                );
                owner.EmitTuplePart(2, plan.RowField, 0);
                owner.EmitConstant(plan.Start, 2);
                owner.EmitOrderedTailMoves([(1, 3), (3, 1)], []);
                EmitRegisterTailTarget(plan.Scan, 4);
                Mark(done);
                owner.EmitNilTest(XRegisterTag, 0, fail);
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);

                return true;
            }

            int test = Label();
            int advance = Label();
            int empty = Label();
            owner.Op(ExactEqualTest, LabelTag, test);
            owner.EmitTypedRegister(3, AtomTypeBits | IntegerTypeBits, lower: lower + 1);
            owner.EmitTypedRegister(2, IntegerTypeBits, lower: lower);
            Resume(plan.Stop, 2);
            Mark(test);
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                advance,
                XRegisterTag,
                4,
                plan.TestTag,
                plan.TestWidth
            );
            owner.EmitTuplePart(4, plan.TestField, 4);
            owner.EmitNonemptyList(4, advance);
            Resume(plan.Found, 2);
            Mark(advance);
            EmitCounterStep(
                plan.Increment,
                2,
                2,
                lower,
                function.Arity
            );
            EmitRegisterTailTarget(plan.Advance, function.Arity);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, fail);
            Resume(plan.Empty, 3);

            return true;

            void Resume(Expr.Call call, int source)
            {
                owner.EmitOrderedTailMoves([(0, 1), (1, source)], []);
                EmitRegisterTailTarget(call, 2);
            }
        }

        private MinimumSearch? ReadPositiveSelection(Expr.Case decision, out string name)
        {
            name = string.Empty;
            if (decision.Value is not Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [_, Expr.Literal { Value: Atom seed }]
                } search
                || !localFunctions.TryGetValue((search.Function, 2), out var root)
                || decision.Clauses is not [
                {
                    Patterns: [Pattern.Variable selected],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Variable integer, Right: Expr.Literal { Value: Integer zero }
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable candidate, Right: Expr.Literal { Value: Atom excluded }
                        }
                    }
                },
                { Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Guard: null }
                ] || !zero.Value.IsZero || !seed.Equals(excluded) || selected.Name == VariableScopeNames.Wildcard
                || integer.Name != selected.Name || candidate.Name != selected.Name
                || ReadMinimumSearch(root) is not { } plan || !seed.Equals(plan.Sentinel))
            {
                return null;
            }

            name = selected.Name;

            return plan;
        }

        private long? ReadPositiveMinimumArgument(FunctionDefinition function, int parameter)
        {
            if (owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return null;
            }

            long? lower = null;
            bool proven = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, invocation) =>
            {
                if (invocation.Arguments[parameter] is not Expr.Variable variable)
                {
                    return false;
                }
                if (caller.Clauses is [{ Guard: null, Body: Expr.Case decision }]
                    && ReadPositiveSelection(decision, out string name) is { } plan && name == variable.Name
                    && HasUnshadowedInvocation(decision.Clauses[0], invocation))
                {
                    long start = (long)plan.Start.Value;
                    lower = lower is null ? start : Math.Min(lower.Value, start);

                    return true;
                }

                if (!caller.IsRecursiveListMapper || ReadStrictRecordMap(caller) is not { } map)
                {
                    return false;
                }

                if (ReferenceEquals(caller, function))
                {
                    return parameter == 1 && ReferenceEquals(map.Recur, invocation);
                }
                if (caller.Arity != 2 || !ReferenceEquals(map.Transform, invocation) || parameter != 0
                    || ReadPositiveMinimumArgument(caller, 1) is not long captured)
                {
                    return false;
                }

                lower = lower is null ? captured : Math.Min(lower.Value, captured);

                return true;
            }
            );

            return proven ? lower : null;
        }

        private bool TryEmitSplitPrepend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable position, Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple
                            {
                                Items: [
                            Pattern.Variable prefix, Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }
                        ]
                            },
                            Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Variable cursor, Right: Expr.Literal { Value: Integer }
                                } subtract, Expr.Variable argument
                        ]
                            } split
                        } match,
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.List { Items: [Expr.Variable moved], Tail: Expr.Variable first },
                            Right: Expr.Variable suffix
                        } append
                ]
                    }
                }] || !DistinctBindings(
                    position,
                    input,
                    prefix,
                    head,
                    rest
                )
                || cursor.Name != position.Name || argument.Name != input.Name || head.Name != moved.Name
                || prefix.Name != first.Name || rest.Name != suffix.Name || !TryResolveOrdinaryCallTarget(split, out var module)
                || module != ListModuleNames.Module || split.Function != ListModuleNames.Split)
            {
                return false;
            }

            int badMatch = Label();
            EmitCounterStep(
                subtract,
                0,
                0,
                ReadPositiveMinimumArgument(function, 0),
                2
            );
            EmitGeneralFrame(2, slots: 1);
            EmitEntryCall(new EntryCall(
                split,
                module,
                [],
                []
            ), subtract.SourceLine == 0 ? location : new(location.File, subtract.SourceLine));
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                badMatch
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, badMatch);
            owner.EmitListParts(
                1,
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitTuplePart(0, 0, 0);
            var previous = CallLocation(split, location);
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(badMatch);
            owner.EmitLine(match.SourceLine == 0 ? CallLocation(split, location)
                : new(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }


        private sealed record StrictRecordMap(
            Atom Tag,
            int Width,
            int Field,
            Expr.Call Transform,
            Expr.Call Recur,
            Expr.Call Rejected,
            Expr.Call Invalid
        );

        private StrictRecordMap? ReadStrictRecordMap(FunctionDefinition function)
        {
            if (function.Arity != 2 || !function.IsRecursiveListMapper || !function.HasNilTerminatedMapperResult
                || owner.IsDeclaredNative((function.Name, 2)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Pattern.List { Items: [AliasPattern alias], Tail: Pattern.Variable tail }, Pattern.Variable capture
                        ],
                    Body: Expr.List
                    {
                        Items: [Expr.RecordUpdate
                        {
                            Value: Expr.Variable record, Fields: [
                                {
                                    Index: var index, Value: Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable parameter, Expr.Variable argument]
                                    } transform
                                }
                            ]
                        } update],
                        Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.Variable forwarded
                            ]
                        } recur
                    }
                },
                {
                    Guard: null, Patterns: [
                            Pattern.List { Items: [Pattern.Variable rejected], Tail: { } skipped }, var ignored
                        ], Body: Expr.Call mismatch
                },
                { Guard: null, Patterns: [var nil, var unused], Body: var done },
                { Guard: null, Patterns: [Pattern.Variable invalid, var other], Body: Expr.Call malformed }
                ] || !TryReadPatternAlias(alias, out var root, out var shape) || shape is not Pattern.Tuple tuple
                || !ReadOnlyField(tuple, out int member, out var tag) || tuple.Items[member] is not Pattern.Variable entry
                || !DistinctBindings(
                    root,
                    entry,
                    tail,
                    capture
                ) || update.Name != tag.Name || update.Arity != tuple.Items.Count
                || index != member || record.Name != root.Name || parameter.Name != capture.Name || argument.Name != entry.Name
                || recur.Function != function.Name || rest.Name != tail.Name || forwarded.Name != capture.Name
                || !IsWildcard(skipped) || !IsWildcard(ignored) || !IsWildcard(unused) || !IsWildcard(other)
                || !IsEmptyListPattern(nil) || !IsNilExpression(done)
                || !Rejects(mismatch, rejected, ErlangErrorReasons.BadMatch)
                || !Rejects(malformed, invalid, ErlangErrorReasons.BadGenerator)
                || !localFunctions.TryGetValue((transform.Function, 2), out var mapper)
                || owner.IsDeclaredNative((transform.Function, 2))
                || !mapper.Clauses.All(clause => ConsResult(clause.Body)))
            {
                return null;
            }

            return new(
                tag,
                tuple.Items.Count,
                member,
                transform,
                recur,
                mismatch,
                malformed
            );

            static bool Rejects(Expr.Call call, Pattern.Variable bound, string reason) =>
                call is
                {
                    Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, DynamicRemote: false,
                    Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value] }]
                } && bound.Name != VariableScopeNames.Wildcard && value.Name == bound.Name && tag.Name == reason;

            static bool ConsResult(Expr body) => body switch
            {
                Expr.Sequence sequence => ConsResult(sequence.Items[^1]),
                Expr.List { Items.Count: > 0 } => true,
                Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.List { Items.Count: > 0 } } => true,
                _ => false
            };
        }

        private bool TryEmitStrictRecordMap(FunctionDefinition function)
        {
            if (ReadStrictRecordMap(function) is not { } plan)
            {
                return false;
            }
            int mismatch = Label();
            int done = Label();
            int malformed = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                mismatch,
                XRegisterTag,
                2,
                plan.Tag,
                plan.Width
            );
            EmitFrameAllocation(3, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.EmitTuplePart(2, plan.Field, 1);
            owner.MoveToX0(YRegisterTag, 0);
            EmitEntryCall(new EntryCall(
                plan.Transform,
                null,
                [],
                []
            ));
            EmitOwnedRecordHeap(plan.Width + 1, 1);
            EmitTypedReplacement(
                plan.Width,
                plan.Field,
                1,
                YRegisterTag,
                1,
                ConsTypeBits
            );
            owner.EmitOrderedTailMoves([], [], [(0, 2), (1, 0)]);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            if (CallLocation(plan.Transform, location) != location)
            {
                owner.EmitLine(location);
            }
            Call(null, plan.Recur.Function, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(mismatch);
            Reject(plan.Rejected, 2);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, malformed);
            owner.instructions.WriteByte(Return);
            Mark(malformed);
            Reject(plan.Invalid, 0);

            return true;

            void Reject(Expr.Call failure, int register)
            {
                var reason = (Expr.Literal)((Expr.Tuple)failure.Arguments[0]).Items[0];
                EmitOwnedRecordHeap(3, register + 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason.Value);
                owner.Operand(XRegisterTag, register);
                EmitRegisterTailTarget(failure, 1);
            }
        }

        private bool TryEmitMinimumCase(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable first, AliasPattern alias],
                    Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable source, _] } search } decision
                }] || !TryReadPatternAlias(alias, out var binding, out var shape) || shape is not Pattern.Tuple tuple
                || !ReadOnlyField(tuple, out int field, out var tag) || tuple.Items[field] is not Pattern.Variable data
                || source.Name != data.Name || ReadPositiveSelection(decision, out string name) is not { } plan
                || decision.Clauses[1].Body is not Expr.Variable fallback || fallback.Name != binding.Name
                || decision.Clauses[0].Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable converted, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Call { Arguments: [Expr.Variable selected, Expr.Variable original] } transform
                    ]
                        } wrap
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable mapped, Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable items, Expr.Variable captured]
                        } helper
                    },
                    Expr.RecordUpdate
                    {
                        Value: Expr.Variable input, Fields: [
                        { Index: var keyIndex, Value: Expr.Variable key }, { Index: var valuesIndex, Value: Expr.Variable values }
                    ]
                    } update
                ]
                }
                || !DistinctBindings(
                    first,
                    binding,
                    data,
                    new Pattern.Variable(name),
                    converted,
                    mapped
                )
                || selected.Name != name || original.Name != first.Name || items.Name != data.Name || captured.Name != name
                || input.Name != binding.Name || update.Name != tag.Name || update.Arity != tuple.Items.Count
                || key.Name != converted.Name || values.Name != mapped.Name || valuesIndex != field || keyIndex >= valuesIndex
                || !TryResolveOrdinaryCallTarget(transform, out var transformModule)
                || !TryResolveOrdinaryCallTarget(wrap, out var wrapModule)
                || !localFunctions.TryGetValue((helper.Function, 2), out var mapper) || ReadStrictRecordMap(mapper) is null)
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                1,
                tag.Name,
                tuple.Items.Count
            ))
            {
                owner.EmitRecordTest(
                    owner.nextLabel - 2,
                    XRegisterTag,
                    1,
                    tag,
                    tuple.Items.Count
                );
            }

            int process = Label();
            EmitGeneralFrame(2, 3, 4);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeProjection(1, field, 1);
            owner.EmitConstant(plan.Sentinel, 1);
            owner.MoveToX0(YRegisterTag, 1);
            EmitEntryCall(new EntryCall(
                search,
                null,
                [],
                []
            ));
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, process);
            owner.EmitTypedRegister(0, AtomTypeBits | IntegerTypeBits, lower: (long)plan.Start.Value);
            owner.LiteralOperand(plan.Sentinel);
            owner.MoveToX0(YRegisterTag, 2);
            owner.EmitFrameReturn(4);

            Mark(process);
            owner.EmitOrderedTailMoves(
                [],
                [],
                [(1, 3)],
                expiredSlots: [3]
            );
            EmitEntryCall(new EntryCall(
                transform,
                transformModule,
                [],
                []
            ), CallLocation(search, location));
            EmitEntryCall(new EntryCall(
                wrap,
                wrapModule,
                [],
                []
            ), CallLocation(transform, location));
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitRangeTrim(2, 2);
            owner.MoveToX0(XRegisterTag, 2);
            EmitEntryCall(new EntryCall(
                helper,
                null,
                [],
                []
            ), CallLocation(wrap, location));
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitTypedReplacement(
                update.Arity,
                valuesIndex,
                0,
                XRegisterTag,
                0,
                ProperListTypeBits,
                (keyIndex, 1)
            );
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitTupleDecisionRanges(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitProjectedLiteralChoice(function) || TryEmitListTupleMatrix(function),
                2 => TryEmitSharedTupleConsRows(function) || TryEmitProjectedAccumulator(function),
                _ => false
            };
        }

        private bool TryEmitProjectedLiteralChoice(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Tuple tuple], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable binding,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable selector, Clauses: [
                                {
                                    Patterns: [MapPattern
                                    {
                                        Fields: [
                                            { Key: Expr.Literal { Value: Atom key }, Value: Pattern.Literal { Value: Atom expected } }
                                ]
                                    }], Guard: null, Body: Expr.Literal { Value: Atom returned }
                                },
                                {
                                    Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                                    Guard: null, Body: Expr.Literal { Value: Atom other }
                                }
                        ]
                            }
                        },
                    Expr.Tuple result
                ]
                    }
                } clause] || !returned.Equals(expected) || returned.Equals(other)
                || ReadTupleRangeInput(clause) is not { } input
                || !input.Fields.TryGetValue(selector.Name, out int position) || input.Fields.Count < 2
                || binding.Name == VariableScopeNames.Wildcard || input.Fields.ContainsKey(binding.Name)
                || result.Items.OfType<Expr.Tuple>().ToArray() is not [Expr.Tuple inner]
                || ReadEntryConstructedArgument(inner, 2, [string.Empty, string.Empty, binding.Name]) is not { } wrap
                || result.Items.OfType<Expr.Variable>().Any(variable => variable.Name == binding.Name)
                || input.Fields.Count + 1 >= FirstReservedXRegister)
            {
                return false;
            }

            var fields = input.Fields.Where(pair => pair.Key != selector.Name).OrderBy(pair => pair.Value).ToArray();
            string[] arguments = [fields[^1].Key, selector.Name, binding.Name, .. fields.SkipLast(1).Select(pair => pair.Key)];
            var outer = new Expr.Tuple(result.Items.Select(item => ReferenceEquals(item, inner)
                ? new Expr.Variable(binding.Name) : item).ToArray());
            if (ReadEntryConstructedArgument(outer, 0, arguments) is not { } pack)
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                0,
                input.Tag.Name,
                tuple.Items.Count
            ))
            {
                owner.EmitRecordTest(
                    owner.nextLabel - 2,
                    XRegisterTag,
                    0,
                    input.Tag,
                    tuple.Items.Count
                );
            }
            int fallback = Label();
            int join = Label();
            owner.EmitTuplePart(0, position, 1);
            EmitMapTest(1, fallback);
            owner.Op(GetMapElements, LabelTag, fallback);
            owner.EmitTypedRegister(1, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, 2);
            // Success already holds the exact value required by the result.
            owner.Op(ExactNotEqualTest, LabelTag, join);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(expected);
            Mark(fallback);
            owner.EmitConstant(other, 2);
            Mark(join);
            EmitOwnedRecordHeap(wrap.HeapWords + pack.HeapWords, 3);
            foreach (var field in fields)
            {
                owner.EmitTuplePart(0, field.Value, Array.IndexOf(arguments, field.Key));
            }

            EmitEntryConstruction(wrap);
            EmitEntryConstruction(pack);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record TupleConsRow(
            List<(int Position, Term Value)> Tests,
            EntryConstructedArgument Construction,
            int Tail
        );

        private bool TryEmitSharedTupleConsRows(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[0].Patterns is not [Pattern.Tuple first, _]
                || first.Items.Count < 2 || first.Items.Count + function.Arity >= FirstReservedXRegister
                || first.Items[0] is not Pattern.Variable { })
            {
                return false;
            }

            var rows = new List<TupleConsRow>();
            int width = first.Items.Count;
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple pattern, Pattern.Variable extra],
                        Body: Expr.List { Items: [Expr.Tuple head] } cons
                    } || pattern.Items.Count != width || extra.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                var names = new HashSet<string>(StringComparer.Ordinal) { extra.Name };
                string[] args = Enumerable.Repeat(string.Empty, width + function.Arity).ToArray();
                args[1] = extra.Name;
                var tests = new List<(int Position, Term Value)>();
                for (int index = 0; index < width; index++)
                {
                    Pattern field = pattern.Items[index];
                    if (field is Pattern.Variable variable)
                    {
                        if (variable.Name != VariableScopeNames.Wildcard)
                        {
                            if (!names.Add(variable.Name))
                            {
                                return false;
                            }
                            args[Register(index)] = variable.Name;
                        }
                    }
                    else if (IsEmptyListPattern(field))
                    {
                        tests.Add((index, Nil.Value));
                    }
                    else if (field is Pattern.Literal { Value: Atom or Integer } literal)
                    {
                        tests.Add((index, literal.Value));
                    }
                    else
                    {
                        return false;
                    }
                }

                int tail = -1;
                if (cons.Tail is not null && (cons.Tail is not Expr.Variable rest || (tail = Array.IndexOf(args, rest.Name)) < 0)
                    || ReadEntryConstructedArgument(head, 0, args) is not { } construction)
                {
                    return false;
                }
                rows.Add(new(tests, construction, tail));
            }

            if (rows[0].Tests.Count == 0 || rows[0].Construction.Operands.Any(o => o.Source == Register(0))
                || rows[0].Tail == Register(0) || rows[1].Tests is not [(0, Atom tag), ..]
                || rows.Skip(1).Any(row => row.Tests.Count == 0 || row.Tests[0].Position != 0 || !tag.Equals(row.Tests[0].Value))
                || rows[^1].Tests.Count != 1 || rows.Skip(1).SkipLast(1).Any(row => row.Tests.Count == 1))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                width,
                failure
            );
            for (int field = 1; field < width; field++)
            {
                owner.EmitTuplePart(0, field, Register(field));
            }

            for (int index = 0; index < rows.Count; index++)
            {
                var row = rows[index];
                if (index == 1)
                {
                    owner.EmitTuplePart(0, 0, Register(0));
                    owner.EmitAtomTest(Register(0), tag.Name, failure);
                }
                int next = index + 1 == rows.Count ? failure : Label();
                foreach (var (position, value) in row.Tests.Where(test => test.Position != 0))
                {
                    if (value is Nil)
                    {
                        owner.EmitNilTest(XRegisterTag, Register(position), next);
                    }
                    else
                    {
                        owner.Op(ExactEqualTest, LabelTag, next);
                        owner.Operand(XRegisterTag, Register(position));
                        owner.LiteralOperand(value);
                    }
                }

                int live = Math.Max(row.Tail, row.Construction.Operands.Max(operand => operand.Source ?? -1)) + 1;
                EmitOwnedRecordHeap(ConsHeapWords + row.Construction.HeapWords, live);
                EmitEntryConstruction(row.Construction);
                owner.Op(PutList, XRegisterTag, 0);
                if (row.Tail < 0)
                {
                    owner.LiteralOperand(Nil.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, row.Tail);
                }
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
                if (next != failure)
                {
                    Mark(next);
                }
            }

            return true;

            int Register(int field) => field == 0 ? width + 1 : field + 1;
        }

        private bool TryEmitProjectedAccumulator(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Tuple outer], Tail: Pattern.Variable rest }, Pattern.Variable acc
                    ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable next, Expr.Call { Arguments: [Expr.Call project, Expr.Variable saved] } combine
                    ]
                    } step
                },
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }, Pattern.Variable fallback
                    ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable more, Expr.List { Items: [Expr.Call { Arguments: [Expr.Variable item] } convert], Tail: Expr.Variable carry }
                    ]
                    } other
                },
                {
                    Guard: null, Patterns: [var empty, Pattern.Variable finish], Body: Expr.Variable returned
                }
            ] || !DistinctBindings(rest, acc) || !DistinctBindings(head, tail, fallback)
                || next.Name != rest.Name || saved.Name != acc.Name || more.Name != tail.Name
                || step.Function != function.Name || other.Function != function.Name || !IsEmptyListPattern(empty)
                || finish.Name == VariableScopeNames.Wildcard || returned.Name != finish.Name
                || item.Name != head.Name || carry.Name != fallback.Name || !HasTupleTag(outer, out var outerTag)
                || outer.Items.Count < 2 || outer.Items[^1] is not Pattern.Tuple inner || !HasTupleTag(inner, out var innerTag)
                || !outer.Items.Skip(1).SkipLast(1).All(IsEmptyListPattern)
                || inner.Items.Count != project.Arguments.Count + 1 || project.Arguments.Count is < 1 or > 2
                || !entries.ContainsKey((function.Name, function.Arity))
                || !TryResolveOrdinaryCallTarget(combine, out var module)
                || ReadEntryCall(convert, [head.Name]) is not { } single)
            {
                return false;
            }

            var variables = inner.Items.Skip(1).OfType<Pattern.Variable>().ToArray();
            if (variables.Length != project.Arguments.Count || !DistinctBindings([rest, acc, .. variables])
                || ReadEntryCall(project, variables.Select(v => v.Name).ToArray()) is not { Constants.Count: 0 } projected
                || project.Arguments.OfType<Expr.Variable>().Select(v => v.Name).Distinct().Count() != variables.Length)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int scalar = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                scalar,
                XRegisterTag,
                2,
                outerTag,
                outer.Items.Count
            );
            for (int index = 1; index < outer.Items.Count - 1; index++)
            {
                owner.EmitTuplePart(2, index, 3);
                owner.EmitNilTest(XRegisterTag, 3, scalar);
            }
            owner.EmitTuplePart(2, outer.Items.Count - 1, 3);
            owner.EmitRecordTest(
                scalar,
                XRegisterTag,
                3,
                innerTag,
                inner.Items.Count
            );
            SavePair(4);
            for (int index = 0; index < variables.Length; index++)
            {
                int destination = project.Arguments.ToList().FindIndex(argument => argument is Expr.Variable actual
                    && actual.Name == variables[index].Name);
                owner.EmitTuplePart(3, index + 1, destination);
            }
            EmitEntryCall(projected with { Moves = [] });
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitEntryCall(new EntryCall(
                combine,
                module,
                [],
                []
            ), CallLocation(project, location));
            owner.EmitOrderedTailMoves([(1, 0)], [], [(0, 0)]);
            EmitPreparedFrameTail(new EntryCall(
                step,
                null,
                [],
                []
            ), location, 1);

            Mark(scalar);
            SavePair(3);
            owner.MoveToX0(XRegisterTag, 2);
            EmitEntryCall(single);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(YRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                other,
                null,
                [],
                []
            ), location, 2);

            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;

            void SavePair(int live)
            {
                EmitFrameAllocation(live, function.Arity);
                for (int index = 0; index < function.Arity; index++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        index,
                        YRegisterTag,
                        index
                    );
                }
            }
        }


        private sealed record TupleMatrixRow(
            Pattern[] Targets,
            Pattern Source,
            Pattern Operation,
            Expr Body
        );

        private Action? ReadMatrixTupleResult(
            TupleMatrixRow row,
            IReadOnlyList<(Pattern Field, int Register)> assignments,
            IReadOnlyList<(int Register, int Field, int Output)>? pending = null,
            int scratch = 0,
            bool includeList = false
        )
        {
            if (row.Body is not Expr.Tuple result || assignments.Count == 0)
            {
                return null;
            }

            string[] inputs = Enumerable.Repeat(string.Empty, assignments.Max(pair => pair.Register) + 1).ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (field, register) in assignments)
            {
                if (field is not Pattern.Variable variable || variable.Name == VariableScopeNames.Wildcard
                    || !names.Add(variable.Name) || inputs[register].Length != 0)
                {
                    return null;
                }
                inputs[register] = variable.Name;
            }

            EntryConstructedArgument? wrap = null;
            var nested = result.Items.Where(item => item is Expr.Tuple || includeList && item is Expr.List).ToArray();
            if (nested.Length != 0)
            {
                if (nested.Length != 1 || scratch >= inputs.Length
                    || ReadEntryConstructedArgument(nested[0], scratch, inputs) is not { } inner
                    || result.Items.OfType<Expr.Variable>().Any(variable => variable.Name == inputs[scratch]))
                {
                    return null;
                }

                const string temporary = "$matrixTuple";
                if (names.Contains(temporary))
                {
                    return null;
                }
                wrap = inner;
                inputs[scratch] = temporary;
                result = new Expr.Tuple(result.Items.Select(item => ReferenceEquals(item, nested[0])
                    ? new Expr.Variable(temporary) : item).ToArray());
            }

            if (ReadEntryConstructedArgument(result, 0, inputs) is not { } output)
            {
                return null;
            }

            var live = output.Operands.Where(o => o.Source.HasValue).Select(o => o.Source!.Value).ToHashSet();
            if (wrap is not null)
            {
                live.Remove(scratch);
                live.UnionWith(wrap.Operands.Where(o => o.Source.HasValue).Select(o => o.Source!.Value));
            }

            var reads = pending ?? [];
            foreach (var (register, _, destination) in reads.Reverse())
            {
                live.Remove(destination);
                live.Add(register);
            }
            int roots = live.DefaultIfEmpty(-1).Max() + 1;

            return () =>
            {
                EmitOwnedRecordHeap(output.HeapWords + (wrap?.HeapWords ?? 0), roots);
                foreach (var (register, field, destination) in reads)
                {
                    owner.EmitTuplePart(register, field, destination);
                }
                if (wrap is not null)
                {
                    EmitEntryConstruction(wrap);
                }
                EmitEntryConstruction(output);
                owner.instructions.WriteByte(Return);
            };
        }

        private bool TryEmitListTupleMatrix(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3)
            {
                return false;
            }

            Atom? common = null;
            var rows = new List<TupleMatrixRow>();
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                    Pattern.Literal { Value: Atom tag }, var destinations, var sources, var operation
                ]
                        }]
                    } || !(common ??= tag).Equals(tag))
                {
                    return false;
                }
                Pattern[]? targets = destinations is Pattern.List { Tail: null } list
                    ? list.Items.ToArray() : IsEmptyListPattern(destinations) ? [] : null;
                if (targets is null || targets.Length > 2 || !targets.All(item => item is Pattern.Variable { Name: not VariableScopeNames.Wildcard }))
                {
                    return false;
                }

                rows.Add(new(
                    targets,
                    sources,
                    operation,
                    clause.Body
                ));
            }

            int fail = owner.nextLabel - 2;
            var pairs = rows.Where(row => row.Targets.Length == 2).ToArray();
            if (common is null || pairs is not [
                {
                    Source: Pattern.List { Items: [var left, var right], Tail: null },
                    Operation: Pattern.Literal { Value: Atom repeated }
                } pair]
                || !Equals(pair.Targets[0], left) || !Equals(pair.Targets[1], right)
                || ReadMatrixTupleResult(pair, [(left, 4), (right, 5)]) is not { } pairResult
                || ReadOneDestination(rows.Where(row => row.Targets.Length == 1).ToArray(), fail) is not { } oneResult
                || ReadEmptyDestination(rows.Where(row => row.Targets.Length == 0).ToArray(), fail) is not { } emptyResult)
            {
                return false;
            }

            owner.EmitRecordTest(
                fail,
                XRegisterTag,
                0,
                common,
                4
            );
            for (int field = 1; field <= 3; field++)
            {
                owner.EmitTuplePart(0, field, field);
            }

            int single = Label();
            // Defer allocation of the empty-list label until the nonempty subtree is numbered.
            int empty = single + oneResult.Labels + 1;
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.EmitNonemptyList(1, single);
            owner.EmitListParts(
                1,
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, fail);
            owner.EmitNonemptyList(2, fail);
            owner.EmitListParts(
                2,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, fail);
            owner.EmitListParts(
                2,
                XRegisterTag,
                6,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, fail);
            owner.EmitAtomTest(3, repeated.Name, fail);
            foreach (var (actual, bound) in new[] { (1, 4), (6, 5) })
            {
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.Operand(XRegisterTag, actual);
                owner.Operand(XRegisterTag, bound);
            }
            pairResult();
            Mark(single);
            owner.EmitNilTest(XRegisterTag, 1, fail);
            oneResult.Emit();
            Mark(Label());
            owner.EmitNilTest(XRegisterTag, 1, fail);
            emptyResult();

            return true;
        }

        private sealed record MatrixSubtree(int Labels, Action Emit);

        private MatrixSubtree? ReadOneDestination(TupleMatrixRow[] rows, int fail)
        {
            // Alternative groups follow source order. Only disjoint tests within a group may be sorted.
            var projected = new Dictionary<Atom, Action<int>>();
            int index = 0;
            int width = 0;
            while (index < rows.Length && rows[index] is { Source: Pattern.Variable source, Operation: Pattern.Tuple shape } row)
            {
                if (!HasTupleTag(shape, out var tag) || shape.Items.Count < 2 || shape.Items.Count + 3 >= FirstReservedXRegister
                    || index > 0 && width != shape.Items.Count || projected.ContainsKey(tag))
                {
                    return null;
                }
                width = shape.Items.Count;
                var fields = new List<(Pattern Field, int Register)> { (row.Targets[0], 4), (source, 2) };
                var pending = new List<(int Register, int Field, int Output)>();
                Action<int>? check = null;
                for (int field = 1; field < width; field++)
                {
                    int x = field + 4;
                    if (shape.Items[field] is Pattern.Tuple nested)
                    {
                        if (check is not null || !HasTupleTag(nested, out var nestedTag) || nested.Items.Count > 3)
                        {
                            return null;
                        }
                        check = next => owner.EmitRecordTest(
                            next,
                            XRegisterTag,
                            x,
                            nestedTag,
                            nested.Items.Count
                        );
                        for (int child = 1; child < nested.Items.Count; child++)
                        {
                            fields.Add((nested.Items[child], child - 1));
                            pending.Add((x, child, child - 1));
                        }
                    }
                    else
                    {
                        fields.Add((shape.Items[field], x));
                    }
                }
                if (ReadMatrixTupleResult(row, fields, pending) is not { } emit)
                {
                    return null;
                }
                projected.Add(tag, next =>
                {
                    check?.Invoke(next);
                    emit();
                });
                index++;
            }

            var exact = new Dictionary<int, Dictionary<Atom, Action>>();
            while (index < rows.Length && rows[index] is
                {
                    Source: Pattern.List { Tail: null, Items.Count: 1 or 2 } list,
                    Operation: Pattern.Literal { Value: Atom op }
                } row)
            {
                int length = list.Items.Count;
                if (!exact.TryGetValue(length, out var choices))
                {
                    exact.Add(length, choices = []);
                }
                var fields = new List<(Pattern Field, int Register)> { (row.Targets[0], 4), (list.Items[0], 1) };
                if (length == 2)
                {
                    fields.Add((list.Items[1], 6));
                }
                if (ReadMatrixTupleResult(row, fields) is not { } emit || !choices.TryAdd(op, emit))
                {
                    return null;
                }
                index++;
            }

            if (projected.Count < 2 || !exact.TryGetValue(1, out var singles) || !exact.TryGetValue(2, out var pairs)
                || index >= rows.Length || rows[index] is not
                {
                    Source: Pattern.Variable all, Operation: Pattern.Literal { Value: Atom any }
                } whole || singles.ContainsKey(any) || pairs.ContainsKey(any)
                || ReadMatrixTupleResult(whole, [(whole.Targets[0], 4), (all, 2)]) is not { } wholeEmit
                || ReadListTupleRemainder(rows[(index + 1)..], fail) is not { } rest)
            {
                return null;
            }

            // Branch joins are the source-list entry, singleton tail, unrestricted shape, shared result and retry.
            int labels = projected.Count + pairs.Count + singles.Count + 5 + rest.Labels;

            return new(
                labels,
                () =>
            {
                var branches = projected.OrderByDescending(entry => entry.Key, AtomDispatchOrder)
                    .Select(entry => (entry.Key, Target: Label(), Emit: entry.Value)).ToArray();
                int lists = Label();
                EmitTupleShapeTest(
                    XRegisterTag,
                    3,
                    width,
                    lists
                );
                owner.EmitTuplePart(3, 0, 1);
                for (int field = 1; field < width; field++)
                {
                    owner.EmitTuplePart(3, field, 4 + field);
                }
                EmitAtomMatrixSelection(1, lists, branches.Reverse().Select(branch => (branch.Key, branch.Target)));
                foreach (var branch in branches)
                {
                    Mark(branch.Target);
                    branch.Emit(lists);
                }

                Mark(lists);
                var doubleTable = Table(pairs);
                int single = Label();
                var singleTable = Table(singles);
                int unrestricted = Label();
                int common = Label();
                int retry = Label();
                owner.EmitNonemptyList(2, unrestricted);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    5
                );
                owner.EmitNonemptyList(5, single);
                owner.EmitListParts(
                    5,
                    XRegisterTag,
                    6,
                    XRegisterTag,
                    5
                );
                owner.EmitNilTest(XRegisterTag, 5, unrestricted);
                Select(doubleTable);
                Mark(single);
                owner.EmitNilTest(XRegisterTag, 5, unrestricted);
                Select(singleTable);
                Mark(unrestricted);
                owner.EmitAtomTest(3, any.Name, retry);
                Mark(common);
                wholeEmit();
                Mark(retry);
                rest.Emit();

                (Atom Key, int Target, Action Emit)[] Table(Dictionary<Atom, Action> group) =>
                    group.OrderByDescending(entry => entry.Key, AtomDispatchOrder)
                        .Select(entry => (entry.Key, Label(), entry.Value)).ToArray();

                void Select((Atom Key, int Target, Action Emit)[] table)
                {
                    EmitAtomMatrixSelection(
                        3,
                        retry,
                        table.Select(entry => (entry.Key, entry.Target)).Append((Key: any, Target: common))
                            .OrderBy(entry => entry.Key, AtomDispatchOrder)
                    );
                    foreach (var entry in table)
                    {
                        Mark(entry.Target);
                        entry.Emit();
                    }
                }
            }
            );
        }

        private MatrixSubtree? ReadListTupleRemainder(TupleMatrixRow[] rows, int fail)
        {
            var atoms = new Dictionary<Atom, Action>();
            Atom? tagged = null;
            Action? handleTuple = null;
            if (rows.Length < 2)
            {
                return null;
            }

            foreach (var row in rows.SkipLast(1))
            {
                if (row.Source is not Pattern.List { Items: [var element], Tail: null })
                {
                    return null;
                }

                if (row.Operation is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var payload] })
                {
                    if (tagged is not null || ReadMatrixTupleResult(
                        row, [(row.Targets[0], 4), (element, 1), (payload, 0)], [(3, 1, 0)]
                    ) is not { } emit)
                    {
                        return null;
                    }
                    tagged = tag;
                    handleTuple = emit;
                }
                else if (row.Operation is not Pattern.Literal { Value: Atom op }
                    || ReadMatrixTupleResult(row, [(row.Targets[0], 4), (element, 1)]) is not { } leaf
                    || !atoms.TryAdd(op, leaf))
                {
                    return null;
                }
            }

            if (tagged is null || handleTuple is null || atoms.Count < 2 || rows[^1] is not
                {
                    Source: Pattern.List { Items: [var head], Tail: Pattern.Variable tail },
                    Operation: Pattern.Tuple
                    {
                        Items: [
                    Pattern.Literal { Value: Atom root }, var context, Pattern.Tuple
                        {
                            Items: [
                        Pattern.Literal { Value: Atom inner }, var first, var second
                    ]
                        }
                ]
                    }
                } rest || ReadMatrixTupleResult(
                    rest,
                    [(rest.Targets[0], 4), (head, 1), (tail, 2), (first, 0), (second, 5), (context, 3)],
                    [(5, 1, 0), (5, 2, 5), (3, 1, 3)],
                    scratch: 2
                ) is not { } append)
            {
                return null;
            }

            return new(
                atoms.Count + 2,
                () =>
            {
                int nonTuple = Label();
                var table = atoms.OrderByDescending(pair => pair.Key, AtomDispatchOrder)
                    .Select(pair => (pair.Key, Target: Label(), Emit: pair.Value)).ToArray();
                int open = Label();
                owner.EmitNonemptyList(2, fail);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitNilTest(XRegisterTag, 2, open);
                owner.Op(IsTuple, LabelTag, nonTuple);
                owner.Operand(XRegisterTag, 3);
                owner.Op(IsTaggedTuple, LabelTag, open);
                owner.EmitTypedRegister(3, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(tagged);
                handleTuple();

                Mark(nonTuple);
                EmitAtomMatrixSelection(3, open, table.Reverse().Select(entry => (entry.Key, entry.Target)));
                foreach (var entry in table)
                {
                    Mark(entry.Target);
                    entry.Emit();
                }

                Mark(open);
                owner.EmitRecordTest(
                    fail,
                    XRegisterTag,
                    3,
                    root,
                    3
                );
                owner.EmitTuplePart(3, 2, 5);
                owner.EmitRecordTest(
                    fail,
                    XRegisterTag,
                    5,
                    inner,
                    3
                );
                append();
            }
            );
        }

        private Action? ReadEmptyDestination(TupleMatrixRow[] rows, int fail)
        {
            if (rows.Length < 4 || rows[^1].Source is not Pattern.Variable { Name: VariableScopeNames.Wildcard }
                || !ReadIdentity(
                    rows[^1],
                    out var last,
                    out var lastTag,
                    out var lastArity
                )
                || rows[^1].Body is not Expr.Call { Arguments: [Expr.Variable value] } call || value.Name != last.Name
                || ReadEntryCall(call, [last.Name]) is not { } tail)
            {
                return null;
            }

            var cases = new Dictionary<int, Atom>();
            Atom? literal = null;
            foreach (var row in rows.SkipLast(1))
            {
                if (!IsEmptyListPattern(row.Source))
                {
                    return null;
                }
                if (row.Operation is Pattern.Literal { Value: Atom atom } && row.Body is Expr.Literal { Value: Atom returned }
                    && returned.Equals(atom) && literal is null)
                {
                    literal = atom;
                }
                else if (!ReadIdentity(
                    row,
                    out var alias,
                    out var tag,
                    out int arity
                )
                    || row.Body is not Expr.Variable result || result.Name != alias.Name || !cases.TryAdd(arity, tag))
                {
                    return null;
                }
            }

            if (literal is null || cases.Count < 2)
            {
                return null;
            }

            return () =>
            {
                var table = cases.OrderByDescending(pair => pair.Key)
                    .Select(pair => (Arity: pair.Key, Target: Label(), Tag: pair.Value)).ToArray();
                int forward = Label();
                int other = Label();
                int fallback = Label();
                owner.EmitNilTest(XRegisterTag, 2, fallback);
                owner.EmitTupleArityDispatch(
                    fallback,
                    table.Reverse().Select(entry => (entry.Arity, entry.Target)).ToArray(),
                    register: 3,
                    typeFailure: other
                );
                foreach (var entry in table)
                {
                    Mark(entry.Target);
                    owner.EmitTuplePart(3, 0, 1);
                    owner.EmitAtomTest(1, entry.Tag.Name, fallback);
                    if (entry.Target != table[^1].Target)
                    {
                        JumpTo(forward);
                    }
                }

                Mark(forward);
                owner.MoveToX0(XRegisterTag, 3);
                owner.instructions.WriteByte(Return);
                Mark(other);
                owner.EmitAtomTest(3, literal.Name, fallback);
                owner.EmitConstant(literal, 0);
                owner.instructions.WriteByte(Return);
                Mark(fallback);
                owner.EmitRecordTest(
                    fail,
                    XRegisterTag,
                    3,
                    lastTag,
                    lastArity
                );
                owner.MoveToX0(XRegisterTag, 3);
                EmitRegisterTailCall(tail);
            };

            static bool ReadIdentity(
                TupleMatrixRow row,
                out Pattern.Variable name,
                out Atom tag,
                out int arity
            )
            {
                name = null!;
                tag = null!;
                arity = 0;
                if (row.Operation is not AliasPattern alias || !TryReadPatternAlias(alias, out name, out var shape)
                    || name.Name == VariableScopeNames.Wildcard || shape is not Pattern.Tuple tuple
                    || !HasTupleTag(tuple, out tag)
                    || !tuple.Items.Skip(1).All(item => item is Pattern.Variable { Name: VariableScopeNames.Wildcard }))
                {
                    return false;
                }

                arity = tuple.Items.Count;

                return true;
            }
        }

        private sealed record TupleRangeInput(
            int Source,
            string[] Arguments,
            Atom Tag,
            int Arity,
            Dictionary<string, int> Fields
        )
        {
            internal string Binding => Arguments[Source];
        }

        private bool TryEmitTupleCallRanges(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts()
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (TryEmitConstructedCapture(function))
            {
                return true;
            }

            if (function.Arity == 0 || owner.exportedFunctions.Contains((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Clauses is not [{ Guard: null } clause])
            {
                return function.Arity == 1 && TryEmitTupleRangeGuards(function);
            }

            if (ReadTupleRangeInput(clause) is not { } input)
            {
                return false;
            }

            var emit = ReadTupleRangeCalls(clause, input, null);
            if (emit is null && (function.Arity != 1 || input.Binding.Length == 0 || clause.Body is not Expr.Sequence)
                || !HasProvenRecordInput(
                    function,
                    input.Source,
                    input.Tag.Name,
                    input.Arity
                ))
            {
                return false;
            }

            if (emit is not null)
            {
                emit();

                return true;
            }

            return TryEmitProjectedCaseSplit(function, input, clause.Body);
        }

        private bool TryEmitConstructedCapture(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable binding, Value: var value },
                    Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 0 }] } fun] } tail
                ]
                    }
                } clause] || !HasUnconditionalParameters(clause)
                || binding.Name == VariableScopeNames.Wildcard
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(variable => variable.Name).ToArray();
            Expr tuple = value is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : value;
            if (parameters.Contains(binding.Name) || tuple is not Expr.Tuple
                || ReadEntryConstructedArgument(tuple, 0, parameters) is not { } plan
                || ReadUsedEntryParameters(new Clause([.. clause.Patterns, binding], null, fun)) is not { } captures
                || !captures.SetEquals([binding.Name]))
            {
                return false;
            }

            owner.EmitClosureAllocation(plan.HeapWords + captures.Count, function.Arity, 1);
            EmitEntryConstruction(plan);
            EmitGeneralClosure(fun, heapChecked: true, captureRegisters: new Dictionary<string, int> { [binding.Name] = 0 });
            EmitRegisterTailTarget(tail with { Module = target }, 1);

            return true;
        }

        private static TupleRangeInput? ReadTupleRangeInput(Clause clause)
        {
            int source = -1;
            Atom? tag = null;
            int width = 0;
            var names = new HashSet<string>(StringComparer.Ordinal);
            var parameters = new string[clause.Patterns.Count];
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < clause.Patterns.Count; i++)
            {
                Pattern shape = clause.Patterns[i];
                if (shape is Pattern.Variable plain)
                {
                    if (plain.Name == VariableScopeNames.Wildcard || !names.Add(plain.Name))
                    {
                        return null;
                    }
                    parameters[i] = plain.Name;
                    continue;
                }

                parameters[i] = string.Empty;
                if (shape is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var binding, out shape)
                        || binding.Name == VariableScopeNames.Wildcard || !names.Add(binding.Name))
                    {
                        return null;
                    }
                    parameters[i] = binding.Name;
                }

                if (source >= 0 || shape is not Pattern.Tuple tuple || !HasTupleTag(tuple, out tag))
                {
                    return null;
                }

                source = i;
                width = tuple.Items.Count;
                for (int field = 1; field < width; field++)
                {
                    if (tuple.Items[field] is not Pattern.Variable member)
                    {
                        return null;
                    }

                    if (member.Name == VariableScopeNames.Wildcard)
                    {
                        continue;
                    }

                    if (!names.Add(member.Name))
                    {
                        return null;
                    }
                    fields.Add(member.Name, field);
                }
            }

            return tag is null || fields.Count == 0 ? null : new(
                source,
                parameters,
                tag,
                width,
                fields
            );
        }

        private bool TryEmitTupleRangeGuards(FunctionDefinition function)
        {
            if (function.Clauses.Count < 2 || ReadTupleRangeInput(function.Clauses[0]) is not { } first)
            {
                return false;
            }

            var groups = new List<(List<Atom> Keys, Action Emit)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int? position = null;
            foreach (Clause clause in function.Clauses)
            {
                if (clause.Guard is null || ReadTupleRangeInput(clause) is not { } input
                    || !first.Tag.Equals(input.Tag) || first.Arity != input.Arity)
                {
                    return false;
                }

                var keys = new List<Atom>();
                string? selector = input.Fields.Keys.FirstOrDefault(name =>
                {
                    keys.Clear();

                    return ReadAtomGuardKeys(clause.Guard, name, keys) && keys.Count > 0;
                });
                if (selector is null || (position ??= input.Fields[selector]) != input.Fields[selector]
                    || !keys.All(key => seen.Add(key.Name))
                    || ReadTupleRangeCalls(clause, input, selector) is not { } emit)
                {
                    return false;
                }

                groups.Add((keys, emit));
            }

            if (seen.Count < 3 || position is not int field)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            // Keep the shape check until closure creation and all local call edges have been checked.
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                first.Tag,
                first.Arity
            );
            owner.EmitTuplePart(0, field, 1);
            var labels = groups.Select(_ => Label()).ToArray();
            owner.EmitMembershipSelect(
                1,
                failure,
                groups.SelectMany((group, index) => group.Keys.Select(key => (Key: key, Label: labels[index])))
                    .OrderBy(pair => pair.Key, AtomDispatchOrder).Select(pair => ((Term)pair.Key, pair.Label))
            );
            for (int index = 0; index < groups.Count; index++)
            {
                Mark(labels[index]);
                groups[index].Emit();
            }

            return true;
        }

        private static Expr[] RangeExpressions(Expr body) =>
            body is Expr.Sequence sequence
                ? sequence.Items.Where((item, index) => index == sequence.Items.Count - 1 || item is not Expr.Literal).ToArray()
                : [body];

        private void EmitRangeProjection(int register, int field, int slot)
        {
            owner.Op(GetTupleElement, XRegisterTag, register);
            owner.Operand(BeamWire.UnsignedTag, field);
            owner.Operand(YRegisterTag, slot);
        }

        private Action? ReadTupleRangeCalls(Clause clause, TupleRangeInput input, string? selector)
        {
            Expr[] expressions = RangeExpressions(clause.Body);
            if (expressions.Length == 0 || expressions[^1] is not Expr.Call)
            {
                return null;
            }

            var calls = new List<Expr.Call>();
            var results = new List<string?>();
            var names = input.Arguments.Concat(input.Fields.Keys).ToHashSet(StringComparer.Ordinal);
            var uses = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (int i = 0; i < expressions.Length; i++)
            {
                var expression = expressions[i];
                string? result = null;
                if (expression is Expr.Match { Pattern: Pattern.Variable variable, Value: var value })
                {
                    result = variable.Name;
                    expression = value;
                }
                if (expression is not Expr.Call call || call.Arguments.Count >= FirstReservedXRegister)
                {
                    return null;
                }
                foreach (var argument in call.Arguments)
                {
                    if (argument is not Expr.Variable actual || !names.Contains(actual.Name))
                    {
                        return null;
                    }
                    if (!uses.TryGetValue(actual.Name, out var points))
                    {
                        uses.Add(actual.Name, points = []);
                    }
                    points.Add(i);
                }
                if (result is not null && (result == VariableScopeNames.Wildcard || !names.Add(result)))
                {
                    return null;
                }
                calls.Add(call);
                results.Add(result);
            }

            // Until an intermediate result must span another call it lives in X0.
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i] is string result && uses.TryGetValue(result, out var reads) && reads[^1] > i + 1)
                {
                    return null;
                }
            }

            int First(string name) => uses.TryGetValue(name, out var sites) ? sites[0] : -1;

            int Last(string name) => uses.TryGetValue(name, out var sites) ? sites[^1] : -1;

            string tuple = input.Binding;
            string[] projections = input.Fields.Keys.Where(name => name != selector && First(name) >= 0)
                .OrderBy(name => input.Fields[name]).ToArray();
            int tupleEnd = Math.Max(Last(tuple), projections.Select(First).DefaultIfEmpty(-1).Max());

            int End(string name) => name == tuple ? tupleEnd : Last(name);

            if (selector is null && (calls.Count == 1
                    ? input.Arguments.Length != 1 || projections.Length < 2 || Last(tuple) >= 0
                    : !projections.Any(name => First(name) > 0))
                || selector is not null && Last(selector) > 0
                || projections.Any(name => First(name) > 0 && Last(name) != First(name)))
            {
                return null;
            }

            string[] saved = input.Arguments.Where(name => End(name) > 0)
                .Concat(projections.Where(name => First(name) == 0 && Last(name) > 0)).Reverse().ToArray();
            string[] registers = selector is null ? input.Arguments.ToArray() : [tuple, selector];
            var stages = new List<Action>();
            if (calls.Count > 1)
            {
                int size = saved.Length;
                int live = registers.Length;
                stages.Add(() => EmitFrameAllocation(live, size));
                // Save inputs before projecting. All remaining slots are defined before the first call.
                for (int index = size - 1; index >= 0; index--)
                {
                    int x = Array.IndexOf(registers, saved[index]);
                    if (x >= 0)
                    {
                        int y = index;
                        stages.Add(() => owner.MoveRegister(
                            XRegisterTag,
                            x,
                            YRegisterTag,
                            y
                        ));
                    }
                }
            }

            for (int i = 0; i < calls.Count; i++)
            {
                if (i > 0)
                {
                    registers = results[i - 1] is string previous && Last(previous) == i ? [previous] : [];
                }

                var loads = projections.Where(name => First(name) == i).ToArray();
                foreach (string name in loads)
                {
                    int field = input.Fields[name];
                    int source = Array.IndexOf(registers, tuple);
                    int slot = Array.IndexOf(saved, name);
                    if (slot >= 0)
                    {
                        if (source < 0)
                        {
                            return null;
                        }
                        stages.Add(() => EmitRangeProjection(source, field, slot));
                        continue;
                    }

                    int from = source >= 0 ? source : Array.IndexOf(saved, tuple);
                    if (from < 0)
                    {
                        return null;
                    }
                    bool reuse = source >= 0 && (Array.IndexOf(saved, tuple) >= 0
                        || name == loads[^1] && Last(tuple) < i);
                    int output = reuse ? source : registers.Length;
                    if (output >= FirstReservedXRegister)
                    {
                        return null;
                    }
                    if (!reuse)
                    {
                        Array.Resize(ref registers, output + 1);
                    }
                    registers[output] = name;
                    stages.Add(() => owner.EmitTuplePart(
                        from,
                        field,
                        output,
                        source >= 0 ? XRegisterTag : YRegisterTag
                    ));
                }

                if (ReadEntryCall(calls[i], registers, saved) is not { } plan)
                {
                    return null;
                }
                stages.Add(() => owner.EmitOrderedTailMoves(plan.Moves, plan.Constants, plan.SavedInputs));
                int frame = saved.Length;
                var previousLine = i == 0 ? location : CallLocation(calls[i - 1], location);
                if (i == calls.Count - 1)
                {
                    if (i == 0)
                    {
                        stages.Add(() => EmitRegisterTailTarget(plan.Call with { Module = plan.Module }, plan.Call.Arguments.Count));
                    }
                    else
                    {
                        stages.Add(() => EmitPreparedFrameTail(plan, previousLine, frame));
                    }
                    break;
                }

                if (i > 0)
                {
                    // Compact a live low slot into an expired high slot before dropping the dead prefix.
                    var retained = saved.Where(name => End(name) > i).ToArray();
                    int removed = frame - retained.Length;
                    if (removed > 0)
                    {
                        if (retained.Length != 1)
                        {
                            return null;
                        }
                        int source = Array.IndexOf(saved, retained[0]);
                        if (source != frame - 1)
                        {
                            stages.Add(() => owner.MoveRegister(
                                YRegisterTag,
                                source,
                                YRegisterTag,
                                frame - 1
                            ));
                        }
                        stages.Add(() => EmitRangeTrim(removed, retained.Length));
                        saved = retained;
                    }
                }

                stages.Add(() => EmitEntryCall(plan with { Moves = [], Constants = [], SavedInputs = null }, previousLine));
            }

            return () =>
            {
                foreach (Action emit in stages)
                {
                    emit();
                }
            };
        }


        private bool ProveTupleAtomField(FunctionDefinition function, TupleRangeInput input, int position)
        {
            var active = new HashSet<(string Name, int Arity)>();

            return Prove(function);

            bool Prove(FunctionDefinition target)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || !active.Add((target.Name, target.Arity)))
                {
                    return false;
                }

                bool proven = HasOnlyLocalCalls(
                    target,
                    1,
                    (caller, invocation) =>
                {
                    if (caller.Arity != 1 || invocation.Arguments is not [Expr.Variable actual]
                        || caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, invocation)) is not { } clause
                        || ReadTupleRangeInput(clause) is not { } source || source.Binding != actual.Name
                        || !input.Tag.Equals(source.Tag) || source.Arity != input.Arity)
                    {
                        return false;
                    }

                    if (clause.Guard is null)
                    {
                        return Prove(caller);
                    }

                    var keys = new List<Atom>();

                    return source.Fields.Any(pair => pair.Value == position
                        && ReadAtomGuardKeys(clause.Guard, pair.Key, keys) && keys.Count != 0);
                }
                );
                active.Remove((target.Name, target.Arity));

                return proven;
            }
        }

        private sealed record TupleDecisionArm(
            EntryCall Probe,
            Atom Success,
            Atom Identity,
            EntryCall Transform,
            EntryCall Tail
        );

        private TupleDecisionArm? ReadTupleDecisionArm(Expr.Case decision, HashSet<string> live, string binding)
        {
            if (decision.Value is not Expr.Call { Arguments: [Expr.Variable root] } probe
                || root.Name != binding || ReadEntryCall(probe, [binding]) is not { } probePlan
                || decision.Clauses is not [
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                            Pattern.Literal { Value: Atom success }, Pattern.Variable first, Pattern.Variable carry
                        ]
                    }], Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable transformed, Value: Expr.Call transform },
                            Expr.Call tail
                        ]
                    }
                },
                { Patterns: [AliasPattern identity], Guard: null, Body: Expr.Variable returned }
                ]
                || !DistinctBindings(first, carry, transformed)
                || live.Contains(first.Name) || live.Contains(carry.Name) || live.Contains(transformed.Name)
                || !TryReadPatternAlias(identity, out var alias, out var shape)
                || alias.Name == VariableScopeNames.Wildcard || returned.Name != alias.Name || live.Contains(alias.Name)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom unchanged }, Pattern.Variable ignored] }
                || live.Contains(ignored.Name) || ignored.Name == alias.Name
                || transform.Arguments is not [Expr.Variable value, Expr.Variable context]
                || value.Name != first.Name || context.Name != binding
                || tail.Arguments is not [Expr.Variable result, Expr.Variable forwarded]
                || result.Name != transformed.Name || forwarded.Name != carry.Name
                || ReadEntryCall(transform, [first.Name, binding]) is not { } transformPlan
                || ReadEntryCall(tail, [transformed.Name, carry.Name]) is not { } tailPlan)
            {
                return null;
            }

            return new(
                probePlan,
                success,
                unchanged,
                transformPlan,
                tailPlan
            );
        }

        private bool TryEmitProjectedCaseSplit(FunctionDefinition function, TupleRangeInput input, Expr body)
        {
            if (function.Arity != 1 || input.Binding.Length == 0 || RangeExpressions(body) is not [
                Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call first },
                Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    { Patterns: [Pattern.Literal { Value: Atom key }], Guard: null, Body: Expr.Case tupleCase },
                    { Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Guard: null, Body: var other }
                ]
                }
            ] || result.Name == VariableScopeNames.Wildcard || result.Name == input.Binding || input.Fields.ContainsKey(result.Name)
                || first.Arguments is not [Expr.Variable firstKey, Expr.Variable argument]
                || firstKey.Name != selector.Name || !input.Fields.TryGetValue(selector.Name, out int keyField)
                || !input.Fields.TryGetValue(argument.Name, out int valueField) || keyField >= valueField
                || ReadEntryCall(first, [selector.Name, argument.Name]) is not { } firstPlan
                || RangeExpressions(other) is not [
                    Expr.Match { Pattern: Pattern.Variable checkedValue, Value: Expr.Call again } check,
                    Expr.Case { Value: Expr.Variable dispatch } tails
                ] || checkedValue.Name != result.Name || dispatch.Name != selector.Name
                || again.Arguments is not [Expr.Variable secondKey, Expr.Variable secondArg]
                || secondKey.Name != selector.Name || secondArg.Name != argument.Name
                || ReadEntryCall(again, [selector.Name, argument.Name]) is not { } repeatPlan
                || tails.Clauses.Count < 3)
            {
                return false;
            }

            var live = input.Fields.Keys.Append(input.Binding).Append(result.Name).ToHashSet(StringComparer.Ordinal);
            if (ReadTupleDecisionArm(tupleCase, live, input.Binding) is not { } arm)
            {
                return false;
            }

            int? shared = null;
            var groups = new Dictionary<Atom, EntryCall>();
            foreach (Clause branch in tails.Clauses)
            {
                if (branch is not
                    {
                        Patterns: [Pattern.Literal { Value: Atom atom }], Guard: null,
                        Body: Expr.Call { Arguments: [Expr.Variable supplied, Expr.Variable field] } tail
                    } || atom.Equals(key) || supplied.Name != result.Name
                    || !input.Fields.TryGetValue(field.Name, out int position) || position == keyField || position == valueField
                    || (shared ??= position) != position || ReadEntryCall(tail, [result.Name, field.Name]) is not { } plan
                    || !groups.TryAdd(atom, plan))
                {
                    return false;
                }
            }
            if (shared is not int sharedField || !ProveTupleAtomField(function, input, keyField))
            {
                return false;
            }

            int success = Label();
            int identity = Label();
            int fallback = Label();
            var alternatives = groups.OrderByDescending(pair => pair.Key, AtomDispatchOrder)
                .Select(pair => (Key: pair.Key, Plan: pair.Value, Label: Label())).ToArray();
            int invalidTuple = Label();
            int unknown = Label();
            int mismatch = Label();

            // First call's normal successor needs the root, both arguments, and its returned value.
            string[] saved = [result.Name, argument.Name, selector.Name, input.Binding];
            int size = saved.Length;
            int rootSlot = Array.IndexOf(saved, input.Binding);
            int selectorSlot = Array.IndexOf(saved, selector.Name);
            int argumentSlot = Array.IndexOf(saved, argument.Name);
            int resultSlot = Array.IndexOf(saved, result.Name);
            EmitGeneralFrame(function.Arity, initializedByMoves: size - 1, slots: size);
            owner.MoveRegister(
                XRegisterTag,
                input.Source,
                YRegisterTag,
                rootSlot
            );
            EmitRangeProjection(input.Source, keyField, selectorSlot);
            EmitRangeProjection(input.Source, valueField, argumentSlot);
            List<(int Destination, int Source)> loads = [(0, selectorSlot), (1, argumentSlot)];
            owner.EmitOrderedTailMoves([], [], loads);
            EmitEntryCall(firstPlan);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                resultSlot
            );
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.EmitTypedRegister(selectorSlot, AtomTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(key);

            // Only the unmodified tuple is live in the first arm. Keep X0 for case_clause through the tag test.
            EmitFrameInitialization(0, rootSlot);
            owner.MoveToX0(YRegisterTag, rootSlot);
            EmitEntryCall(arm.Probe, CallLocation(first, location));
            owner.EmitTupleArityDispatch(invalidTuple, [(2, identity), (3, success)]);
            Mark(success);
            owner.EmitTuplePart(0, 0, 1);
            int carrySlot = rootSlot - 1;
            EmitRangeProjection(0, 2, carrySlot);
            owner.EmitAtomTest(1, arm.Success.Name, invalidTuple);
            owner.EmitTuplePart(0, 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                rootSlot,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                carrySlot,
                YRegisterTag,
                rootSlot
            );
            EmitRangeTrim(rootSlot, 1);
            EmitEntryCall(arm.Transform, CallLocation(arm.Probe.Call, location));
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitPreparedFrameTail(arm.Tail, CallLocation(arm.Transform.Call, location), 1);

            Mark(identity);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, arm.Identity.Name, invalidTuple);
            owner.EmitFrameReturn(size);

            // A subsequent match of a bound variable is an equality check, even for identical calls.
            Mark(fallback);
            owner.EmitOrderedTailMoves(
                [],
                [],
                loads,
                expiredSlots: [argumentSlot]
            );
            EmitEntryCall(repeatPlan, CallLocation(first, location));
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, resultSlot);
            owner.EmitTuplePart(
                rootSlot,
                sharedField,
                0,
                YRegisterTag
            );
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(selectorSlot, AtomTypeBits, registerTag: YRegisterTag);
            owner.EmitMembershipSelectTable(unknown, alternatives.Reverse().Select(item => ((Term)item.Key, item.Label)).ToArray());
            foreach (var item in alternatives)
            {
                Mark(item.Label);
                owner.EmitOrderedTailMoves([(1, 0)], [], [(0, resultSlot)]);
                EmitPreparedFrameTail(item.Plan, CallLocation(again, location), size);
            }

            Mark(invalidTuple);
            EmitCaseEnd(CaseSourceLocation(tupleCase));
            Mark(unknown);
            if (CaseSourceLocation(tails) is { } caseLine)
            {
                owner.EmitLine(caseLine);
            }
            owner.Op(CaseEnd, YRegisterTag, selectorSlot);
            Mark(mismatch);
            owner.EmitLine(check.SourceLine == 0 ? CallLocation(again, location)
                : new(check.PreprocessorFile ?? location.File, check.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
