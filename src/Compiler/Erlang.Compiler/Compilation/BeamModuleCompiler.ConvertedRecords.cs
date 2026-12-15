using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ConvertedState(Expr.Call Convert, string? Module, Expr.Call Recur);
        private sealed record StateOperand(
            Atom Tag,
            int Width,
            int Field,
            Erlang.Pattern.Variable State,
            Erlang.Pattern.Variable Item
        )
        {
            internal bool Projects(Expr.RecordAccess access) =>
                access.Value is Expr.Variable source && source.Name == State.Name && access.Arity == Width
                    && access.Name == Tag.Name && access.Index > 0 && access.Index < Width;

            internal bool Replaces(Expr.RecordUpdate update) =>
                update.Value is Expr.Variable source && source.Name == State.Name && update.Arity == Width
                    && update.Name == Tag.Name && update.Fields is [var field] && field.Index == Field;
        }

        private ConvertedState? ReadConvertedState(FunctionDefinition function)
        {
            int arity = function.Arity;
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || arity == 0 || arity + 5 >= FirstReservedXRegister
                || function.Clauses.Count < 2 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.Call { Arguments: [Expr.Variable input] } convert
                        },
                        Expr.Call { Module: null, DynamicRemote: false, Arguments: [.., Expr.Variable output] } recur
                    ]
                    }
                } row || recur.Function != function.Name || recur.Arguments.Count != arity
                || input.Name != state.Name || next.Name != output.Name || !TryResolveOrdinaryCallTarget(convert, out var module))
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, next, state))
            {
                return null;
            }
            for (int i = 0; i < arity - 1; i++)
            {
                if (row.Patterns[i] is not Erlang.Pattern.Variable parameter || !BindOnce(names, parameter)
                    || recur.Arguments[i] is not Expr.Variable forwarded || forwarded.Name != parameter.Name)
                {
                    return null;
                }
            }

            return new(convert, module, recur);
        }

        private void EmitConvertedState(ConvertedState branch)
        {
            int arity = branch.Recur.Arguments.Count;
            int slots = arity - 1;
            EmitFrameAllocation(arity, slots);
            for (int i = 0; i < slots; i++)
            {
                SaveOutgoingX(slots - i - 1, i);
            }
            if (slots != 0)
            {
                owner.MoveToX0(XRegisterTag, slots);
            }
            var at = EmitBranchCall(branch.Convert with { Module = branch.Module }, location);
            if (slots != 0)
            {
                for (int i = slots - 1; i > 0; i--)
                {
                    ReloadOutgoingY(slots - i - 1, i);
                }
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    slots
                );
                ReloadOutgoingY(slots - 1, 0);
            }

            EmitPreparedFrameTail(new EntryCall(
                branch.Recur,
                null,
                [],
                []
            ), at, slots);
        }

        private static StateOperand? ReadStateOperand(Erlang.Pattern pattern)
        {
            if (pattern is not AliasPattern alias || !TryReadPatternAlias(alias, out var state, out var layout)
                || layout is not Erlang.Pattern.Tuple tuple || !ReadOnlyField(tuple, out int field, out var tag)
                || tuple.Items[field] is not Erlang.Pattern.Variable item || !DistinctBindings(state, item))
            {
                return null;
            }

            return new(
                tag,
                tuple.Items.Count,
                field,
                state,
                item
            );
        }

        private bool IsDirectStateBif(Expr expression, string name, string parameter) =>
            expression is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument] } call
            && argument.Name == parameter && call.Function == name && owner.ResolvesErlangBif(call);

        private bool TryEmitConvertedRecordPredicates(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || ReadConvertedState(function) is not { } fallback)
            {
                return false;
            }

            var columns = new SortedDictionary<int, (StateOperand State, byte Test, Term Result)>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadStateOperand(row.Patterns[^1]) is not { } record || row.Body is not Expr.Literal result
                    || row.Guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: var shape,
                        Right: Expr.Call { Function: AutoImportNames.IsBinary or AutoImportNames.IsList } predicate
                    } || owner.ReadRecordTest(shape) is not { Value: Expr.Variable state } test
                    || !IsDirectStateBif(predicate, predicate.Function, record.Item.Name)
                    || test.Arity != record.Width || !test.Name.Equals(record.Tag) || state.Name != record.State.Name
                    || !columns.TryAdd(record.Width, (record, predicate.Function == AutoImportNames.IsBinary ? IsBinary : IsList, result.Value)))
                {
                    return false;
                }

                var names = new HashSet<string>(StringComparer.Ordinal) { record.Item.Name, record.State.Name };
                foreach (var argument in row.Patterns.SkipLast(1))
                {
                    if (!IsEffectWildcard(argument) && (argument is not Erlang.Pattern.Variable variable || !BindOnce(names, variable)))
                    {
                        return false;
                    }
                }
            }

            int source = function.Arity - 1;
            int temporary = function.Arity;
            var rows = columns.Reverse().Select(row => (row.Value, Target: Label())).ToArray();
            int convert = Label();
            owner.EmitTupleArityDispatch(convert, rows.Reverse().Select(row => (row.Value.State.Width, row.Target)).ToArray(), source);
            foreach (var ((record, test, result), label) in rows)
            {
                Mark(label);
                owner.EmitTuplePart(source, 0, temporary);
                owner.EmitAtomTest(temporary, record.Tag.Name, convert);
                owner.EmitTuplePart(source, record.Field, temporary);
                owner.Op(test, LabelTag, convert);
                owner.Operand(XRegisterTag, temporary);
                owner.EmitConstant(result, 0);
                owner.instructions.WriteByte(Return);
            }

            Mark(convert);
            EmitConvertedState(fallback);

            return true;
        }

        private void EmitStateByteSize(
            Expr.Call size,
            int source,
            int live,
            int output,
            int tag = XRegisterTag,
            int destinationTag = XRegisterTag
        )
        {
            owner.EmitCallLine(size, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.ByteSize, 1));
            owner.EmitTypedRegister(
                source,
                MatchableTypeBits,
                registerTag: tag,
                unit: BitSyntaxDefaults.BinaryUnit
            );
            owner.Operand(destinationTag, output);
        }

        private void EmitStateSizeTest(
            byte opcode,
            int fail,
            int size,
            int limit
        )
        {
            owner.Op(opcode, LabelTag, fail);
            owner.EmitTypedRegister(
                size,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.Operand(XRegisterTag, limit);
        }

        private void EmitNewFieldValue(
            StateOperand record,
            int source,
            int value,
            int kind
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, record.Width);
            owner.EmitTypedRegister(source, TupleTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, record.Field + 1);
            owner.EmitTypedRegister(value, kind, unit: kind == MatchableTypeBits ? BitSyntaxDefaults.BinaryUnit : null);
        }

        private sealed record SliceProducer(
            Expr.Call Part,
            Expr.Binary Distance,
            Expr.Call Recur,
            Expr.Call Final,
            Expr.Call Measure,
            Expr.Apply? Apply,
            Expr.Call? Selected,
            Expr.Binary? Advance
        );

        private bool TryEmitSliceProducer(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || ReadSliceProducer(function) is not { } plan)
            {
                return false;
            }

            bool spans = plan.Apply is not null;
            int cursor = spans ? 1 : 2;
            int position = spans ? 3 : 1;
            int arity = function.Arity;
            int item = arity;
            int tail = spans ? item + 1 : cursor;
            int distance = spans ? tail + 1 : item + 1;
            int done = Label();
            bool seeded = false;
            bool proper = true;
            // On a successful recursive edge the subtraction has proved
            // the new position numeric. Check all nonrecursive seeds too.
            bool numeric = HasOnlyLocalCalls(
                function,
                arity,
                (_, call) =>
            {
                if (ReferenceEquals(call, plan.Recur))
                {
                    return true;
                }

                seeded = true;
                proper &= IsProperListGeneratorCall(call.Arguments[cursor]);

                return call.Arguments[position] is Expr.Literal { Value: Integer or FloatTerm };
            }
            ) && seeded;

            owner.Op(IsNonemptyList, LabelTag, done);
            owner.Operand(XRegisterTag, cursor);
            owner.Op(GetList, XRegisterTag, cursor);
            owner.Operand(XRegisterTag, item);
            owner.Operand(XRegisterTag, tail);
            if (spans)
            {
                owner.EmitTupleCheck(item, 2, failure);
                owner.EmitTuplePart(item, 0, cursor);
            }

            var at = location;
            owner.EmitArithmeticLine(plan.Distance.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Minus, distance);
            owner.Operand(XRegisterTag, spans ? cursor : item);
            Position();
            owner.Operand(XRegisterTag, distance);
            int frame = spans ? 6 : 3;
            EmitFrameAllocation(distance + 1, frame, SlicePairHeapWords);
            if (spans)
            {
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(cursor, 1);
                SaveOutgoingX(item, 2);
                SaveOutgoingX(tail, 3);
                SaveOutgoingX(2, 4);
                SaveOutgoingX(0, 5);
            }
            else
            {
                SaveOutgoingX(item, 0);
                SaveOutgoingX(tail, 1);
                SaveOutgoingX(0, 2);
            }

            at = Part(plan.Part, distance, at);
            if (plan.Apply is { } apply)
            {
                // Keep the original tuple for the second slice. Its length
                // is first needed after both calls and the user callback.
                ReloadOutgoingY(5, 2);
                SaveOutgoingX(0, 0);
                ReloadOutgoingY(2, 1);
                owner.MoveToX0(XRegisterTag, 2);
                at = EmitBranchCall(plan.Selected!, at);
                ReloadOutgoingY(4, 1);
                owner.EmitArithmeticLine(apply.SourceLine, ref at);
                EmitSliceCallback(function, plan.Recur);
                owner.EmitTuplePart(
                    2,
                    1,
                    1,
                    YRegisterTag
                );
                owner.EmitArithmeticLine(plan.Advance!.SourceLine, ref at);
                EmitCheckedArithmetic(ErlangOperators.Plus, 2);
                owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, position);
                ReloadOutgoingY(3, 1);
                ReloadOutgoingY(5, arity);
                SaveOutgoingX(0, 5);
                ReloadOutgoingY(4, 2);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    4
                );
            }
            else
            {
                ReloadOutgoingY(0, position);
                ReloadOutgoingY(2, arity);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(1, cursor);
            }

            int retained = spans ? 2 : 1;
            EmitRangeTrim(frame - retained, retained);
            owner.MoveToX0(XRegisterTag, arity);
            EmitBranchCall(plan.Recur, at);
            EmitOwnedRecordHeap(ConsHeapWords * retained, 1);
            for (int slot = retained - 1; slot >= 0; slot--)
            {
                EmitFormatCons(
                    YRegisterTag,
                    slot,
                    XRegisterTag,
                    0,
                    0
                );
            }

            owner.EmitFrameReturn(retained);

            Mark(done);
            // Only plain cons patterns accept every head. A tuple pattern
            // still needs the failure edge for a malformed list member.
            if (spans || !numeric || !proper)
            {
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, cursor);
            }

            int live = position + 1;
            owner.EmitCallLine(plan.Measure, location);
            EmitSizeInstruction(plan.Measure.Function, 0, live);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, cursor);
            EmitCheckedArithmetic(ErlangOperators.Minus, arity);
            owner.EmitTypedRegister(
                cursor,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            Position();
            owner.Operand(XRegisterTag, cursor);
            EmitFrameAllocation(arity, 0, SlicePairHeapWords);
            Part(plan.Final, cursor, CallLocation(plan.Measure, location));
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            owner.EmitFrameReturn(0);

            return true;

            void Position()
            {
                if (numeric)
                {
                    owner.EmitTypedRegister(position, NumberTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, position);
                }
            }

            BeamSourceLocation Part(Expr.Call call, int length, BeamSourceLocation previous)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, position);
                owner.Operand(XRegisterTag, length);

                return EmitBranchCall(call, previous);
            }
        }

        private const int SlicePairHeapWords = 3;
        private const int OtherOperandBits = IdentifierTypeBits | MatchableTypeBits | MapTypeBits | FunTypeBits;

        private void EmitSliceCallback(FunctionDefinition function, Expr.Call recur)
        {
            if (HasGuardedFunctionColumn(function, 2, 1) || HasDirectCallbackArity(function, 2, 1))
            {
                owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTypedRegister(1, FunTypeBits);
            }
            else if (HasOnlyLocalCalls(function, function.Arity, (caller, call) =>
                ReferenceEquals(call, recur) || HasMixedCallbackSource(caller, call)))
            {
                // beam_types joins bitstrings and closures as 'other'.
                // This says nothing about callability or the function arity.
                owner.Op(CallFunTyped, AtomTag, owner.Intern(UncheckedArityCallAtom));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTypedRegister(1, OtherOperandBits);
            }
            else
            {
                owner.Op(CallFun, BeamWire.UnsignedTag, 1);
            }
        }

        private bool HasMixedCallbackSource(FunctionDefinition caller, Expr.Call call)
        {
            if (call.Arguments[2] is not Expr.Variable callback)
            {
                return false;
            }

            foreach (var row in caller.Clauses)
            {
                Expr body = row.Body is Expr.Try attempt ? attempt.Body : row.Body;
                if (body is not Expr.Sequence sequence)
                {
                    continue;
                }

                var mixed = new HashSet<string>(StringComparer.Ordinal);
                bool bound = false;
                foreach (var step in sequence.Items)
                {
                    if (ReferenceEquals(step, call) || step is Expr.Call outer && outer.Arguments.Any(v => ReferenceEquals(v, call)))
                    {
                        return bound;
                    }

                    if (step is Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.OrElse,
                                Left: Expr.Call { Arguments: [Expr.Variable first] } binary, Right: var second
                            }
                        } && row.Patterns.OfType<Erlang.Pattern.Variable>().FirstOrDefault(p => p.Name == first.Name) is { } data
                        && IsUnaryEntryTest(binary, AutoImportNames.IsBinary, data) && IsBoundFunctionTest(second, data, 1))
                    {
                        mixed.Add(data.Name);
                    }

                    if (step is Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value,
                            Value: Expr.Case choice
                        } && value.Name == callback.Name)
                    {
                        bound = choice.Clauses.All(arm =>
                        {
                            var result = arm.Body is Expr.Sequence block ? block.Items[^1] : arm.Body;

                            return result is Expr.Fun || result is Expr.Variable variable && mixed.Contains(variable.Name);
                        });
                    }
                }
            }

            return false;
        }

        private SliceProducer? ReadSliceProducer(FunctionDefinition function)
        {
            if (function.Arity is not (3 or 4) || function.Clauses is not [
                {
                    Guard: null, Body: Expr.List
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [
                    Expr.Variable source, Expr.Tuple
                            {
                                Items: [Expr.Variable offset, Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Call
                                    {
                                        Function: AutoImportNames.ByteSize,
                                        Arguments: [Expr.Variable data]
                                    } measure, Right: Expr.Variable start
                                }]
                            }
                ]
                        } final], Tail: null
                    }
                } stop,
                {
                    Guard: null, Body: Expr.List
                    {
                        Items: var items, Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable again, ..]
                        } recur
                    }
                } step
            ] || items is not [Expr.Call
            {
                Arguments: [Expr.Variable original, Expr.Tuple
                {
                    Items: [
                        Expr.Variable current, Expr.Binary
                    {
                        Operator: ErlangOperators.Minus, Left: Expr.Variable index,
                        Right: Expr.Variable from
                    } distance
                    ]
                }]
            } part, ..
                ] || !owner.ResolvesErlangBif(measure)
                || !TryResolveOrdinaryCallTarget(part, out _) || !TryResolveOrdinaryCallTarget(final, out _)
                || recur.Function != function.Name || recur.Arguments.Count != function.Arity
                || source.Name != data.Name || offset.Name != start.Name || original.Name != again.Name
                || from.Name != current.Name || step.Patterns[0] is not Erlang.Pattern.Variable subject || subject.Name != original.Name
                || stop.Patterns[0] is not Erlang.Pattern.Variable input || input.Name != source.Name)
            {
                return null;
            }

            bool spans = function.Arity == 4;
            int position = spans ? 3 : 1;
            int cursor = spans ? 1 : 2;
            if (!IsEmptyListPattern(stop.Patterns[cursor])
                || stop.Patterns[position] is not Erlang.Pattern.Variable end || end.Name != start.Name || !DistinctBindings(input, end)
                || step.Patterns[position] is not Erlang.Pattern.Variable initial || initial.Name != current.Name
                || step.Patterns[cursor] is not Erlang.Pattern.List { Items: [var item], Tail: Erlang.Pattern.Variable tail }
                || recur.Arguments[cursor] is not Expr.Variable remaining || remaining.Name != tail.Name)
            {
                return null;
            }

            if (!spans)
            {
                if (items.Count != 1 || item is not Erlang.Pattern.Variable number || number.Name != index.Name
                    || recur.Arguments[position] is not Expr.Variable next || next.Name != number.Name
                    || !DistinctBindings(
                        subject,
                        initial,
                        tail,
                        number
                    ))
                {
                    return null;
                }

                return new SliceProducer(
                    part,
                    distance,
                    recur,
                    final,
                    measure,
                    null,
                    null,
                    null
                );
            }

            if (!IsEffectWildcard(stop.Patterns[2]) || item is not Erlang.Pattern.Tuple
                {
                    Items: [
                Erlang.Pattern.Variable begin, Erlang.Pattern.Variable length
            ]
                } || begin.Name != index.Name || step.Patterns[2] is not Erlang.Pattern.Variable callback
                || !DistinctBindings(
                    subject,
                    begin,
                    length,
                    callback,
                    initial,
                    tail
                )
                || items is not [_, Expr.Apply
                {
                    Function: Expr.Variable target,
                    Arguments: [Expr.Call { Arguments: [Expr.Variable same, Expr.Tuple pair] } selected]
                } apply]
                || target.Name != callback.Name || !MatchesVariables(pair.Items, begin, length) || same.Name != subject.Name
                || !TryResolveOrdinaryCallTarget(selected, out _) || recur.Arguments[2] is not Expr.Variable forwarded
                || forwarded.Name != callback.Name || recur.Arguments[position] is not Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Variable left, Right: Expr.Variable right
                } advance || left.Name != begin.Name || right.Name != length.Name)
            {
                return null;
            }

            return new SliceProducer(
                part,
                distance,
                recur,
                final,
                measure,
                apply,
                selected,
                advance
            );
        }

        private bool TryEmitConvertedBinarySlice(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [var alias], Guard: Expr.Call check, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable width, Value: Expr.RecordAccess limit },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Patterns.Count: 0, Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Call size, Right: Expr.Variable boundary
                                },
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match
                                    {
                                        Value: Expr.Variable source, Pattern: BitPattern
                                        {
                                            Segments: [
                                            {
                                                Value: Erlang.Pattern.Variable prefix,
                                                Specification:
                                                {
                                                    Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit,
                                                    Size: Expr.Variable length, Signed: false
                                                }
                                            },
                                            {
                                                Value: Erlang.Pattern.Variable suffix,
                                                Specification: { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null, Signed: false }
                                            }
                                        ]
                                        }
                                    } split,
                                    Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable updated,
                                        Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable rest }] } replacement
                                    },
                                    Expr.Tuple { Items: [Expr.Literal more, Expr.Variable part, Expr.Variable result] }
                                ]
                                }
                            },
                            {
                                Patterns.Count: 0, Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Less, Left: Expr.Call repeated, Right: Expr.Variable same
                                },
                                Body: Expr.Tuple { Items: [Expr.Literal finish, Expr.Variable remaining, Expr.RecordAccess total] }
                            }
                        ]
                        }
                    ]
                    }
                }, _
            ] || ReadConvertedState(function) is not { } fallback || ReadStateOperand(alias) is not { } record
                || !DistinctBindings(
                    record.State,
                    record.Item,
                    width,
                    prefix,
                    suffix,
                    updated
                )
                || !record.Projects(limit) || !record.Projects(total) || !record.Replaces(replacement)
                || !IsDirectStateBif(check, AutoImportNames.IsBinary, record.Item.Name)
                || !IsDirectStateBif(size, AutoImportNames.ByteSize, record.Item.Name)
                || !IsDirectStateBif(repeated, AutoImportNames.ByteSize, record.Item.Name)
                || record.Item.Name != source.Name || length.Name != width.Name || remaining.Name != record.Item.Name
                || width.Name != boundary.Name || width.Name != same.Name || suffix.Name != rest.Name
                || part.Name != prefix.Name || updated.Name != result.Name)
            {
                return false;
            }

            int last = Label();
            int convert = Label();
            int failed = Label();
            owner.EmitRecordTest(
                convert,
                XRegisterTag,
                0,
                record.Tag,
                record.Width
            );
            owner.EmitTuplePart(0, record.Field, 1);
            owner.Op(IsBinary, LabelTag, convert);
            owner.Operand(XRegisterTag, 1);
            EmitStateByteSize(
                size,
                1,
                2,
                2
            );
            owner.EmitTuplePart(0, limit.Index, 3);
            EmitStateSizeTest(
                IsGreaterOrEqual,
                last,
                2,
                3
            );
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(GetBinarySegment, LabelTag, failed);
            owner.EmitMatchContext(2);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.EmitTypedRegister(3, NumberTypeBits, upper: MaximumBitSize);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.Op(GetBinaryTail, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 4);
            EmitOwnedRecordHeap(record.Width + 5, 4);
            EmitNewFieldValue(
                record,
                0,
                1,
                MatchableTypeBits
            );
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(more.Value);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(last);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTuplePart(0, total.Index, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(finish.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(convert);
            EmitConvertedState(fallback);
            Mark(failed);
            if (split.SourceLine > 0)
            {
                owner.EmitLine(new(split.PreprocessorFile ?? location.File, split.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 1);

            return true;
        }

        private static bool IsStateCons(Expr expression, string input, string tail) =>
            expression is Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable rest }
            && head.Name == input && rest.Name == tail;

        private EntryCall[]? ReadConsConsumption(Expr expression, string head, string tail)
        {
            var chain = new List<EntryCall>();
            while (expression is Expr.Call { Arguments: [var value] } call && TryResolveOrdinaryCallTarget(call, out var module))
            {
                chain.Add(new(
                    call,
                    module,
                    [],
                    []
                ));
                expression = value;
            }
            if (chain.Count == 0 || !IsStateCons(expression, head, tail))
            {
                return null;
            }

            chain.Reverse();

            return chain.ToArray();
        }

        private bool TryEmitConvertedBinaryCons(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, var alias],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: Expr.Call test, Right: Expr.Call list },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable length, Value: Expr.Call size },
                        Expr.Match { Pattern: Erlang.Pattern.Variable width, Value: Expr.RecordAccess limit },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Patterns.Count: 0, Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable actual, Right: Expr.Variable expected
                                },
                                Body: Expr.Tuple
                                {
                                    Items: [
                                    Expr.Literal more, Expr.RecordUpdate { Fields: [{ Value: var cons }] } replacement
                                ]
                                }
                            },
                            {
                                Patterns.Count: 0, Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Less, Left: Expr.Variable measured, Right: Expr.Variable boundary
                                },
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var finish },
                                    Expr.Tuple { Items: [Expr.Literal done, Expr.Variable result] }
                                ]
                                }
                            }
                        ]
                        } choice
                    ]
                    }
                }, _
            ] || ReadConvertedState(function) is not { } fallback || ReadStateOperand(alias) is not { } record
                || !DistinctBindings(
                    input,
                    record.State,
                    record.Item,
                    length,
                    width,
                    bound
                )
                || !record.Projects(limit) || !record.Replaces(replacement)
                || !IsDirectStateBif(test, AutoImportNames.IsBinary, input.Name) || !IsListGuard(list, record.Item.Name)
                || !IsDirectStateBif(size, AutoImportNames.ByteSize, input.Name)
                || length.Name != actual.Name || width.Name != expected.Name || length.Name != measured.Name
                || width.Name != boundary.Name || bound.Name != result.Name || !IsStateCons(cons, input.Name, record.Item.Name)
                || ReadConsConsumption(finish, input.Name, record.Item.Name) is not { } consume)
            {
                return false;
            }

            int last = Label();
            int convert = Label();
            int failed = Label();
            owner.EmitRecordTest(
                convert,
                XRegisterTag,
                1,
                record.Tag,
                record.Width
            );
            owner.Op(IsBinary, LabelTag, convert);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTuplePart(1, record.Field, 2);
            owner.Op(IsList, LabelTag, convert);
            owner.Operand(XRegisterTag, 2);
            EmitStateByteSize(
                size,
                0,
                3,
                3
            );
            owner.EmitTuplePart(1, limit.Index, 4);
            EmitStateSizeTest(
                ExactEqualTest,
                last,
                3,
                4
            );
            EmitOwnedRecordHeap(record.Width + 4 + ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 0);
            EmitNewFieldValue(
                record,
                1,
                0,
                ConsTypeBits
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(more.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            Mark(last);
            EmitStateSizeTest(
                IsLess,
                failed,
                3,
                4
            );
            EmitFrameAllocation(3, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 0);
            EmitProjectionChain(consume, CallLocation(size, location));
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(done.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(convert);
            EmitConvertedState(fallback);
            Mark(failed);
            if (choice.SourceLine != 0)
            {
                owner.EmitLine(new(choice.PreprocessorFile ?? location.File, choice.SourceLine));
            }
            owner.instructions.WriteByte(IfEnd);

            return true;
        }
    }
}
