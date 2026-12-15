using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BinaryStateGuard(
            Atom Parent,
            StatePartition Field,
            Pattern.Variable Alias,
            Expr.Tuple Output
        );

        private static BinaryStateGuard? ReadBinaryStateGuard(Clause row)
        {
            if (row.Patterns[1] is not AliasPattern state || !TryReadPatternAlias(state, out var alias, out var shape)
                || IsWildcard(alias)
                || shape is not MapPattern
                {
                    Fields: [
                        {
                            Key: Expr.Literal { Value: Atom parent }, Value: MapPattern
                            {
                                Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Pattern.Tuple tuple }]
                            }
                        }]
                }
                || ReadStatePartition(key, tuple, []) is not { Expected: not null, Bindings.Count: 0 } field
                || row.Body is not Expr.Tuple { Items: [var value, Expr.Variable kept] } || kept.Name != alias.Name
                || (value is Expr.RecordConstruction create ? RecordExpressions.Create(create) : value) is not Expr.Tuple output)
            {
                return null;
            }

            return new(
                parent,
                field,
                alias,
                output
            );
        }

        private void EmitBinaryStateGuard(
            BinaryStateGuard guard,
            int target,
            int resume,
            int invalid
        )
        {
            EmitMapTest(1, invalid);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                resume,
                (guard.Parent, XRegisterTag, target)
            );
            EmitMapTest(target, resume);
            var field = guard.Field;
            EmitKnownMapFields(
                XRegisterTag,
                target,
                resume,
                (field.Key, XRegisterTag, target)
            );
            owner.EmitRecordTest(
                resume,
                XRegisterTag,
                target,
                field.Tag,
                field.Arity
            );
            owner.EmitTuplePart(target, field.Test, target);
            owner.Op(ExactEqualTest, LabelTag, resume);
            owner.Operand(XRegisterTag, target);
            owner.LiteralOperand(field.Expected!);
        }

        private static Term? ReadConstantPairHead(Clause clause) =>
            clause is { Guard: null, Patterns: [_, Pattern.Variable input], Body: Expr.Tuple { Items: [var value, Expr.Variable kept] } }
            && !IsWildcard(input) && input.Name == kept.Name
            && TryFoldSourceConstant(value is Expr.RecordConstruction record ? RecordExpressions.Create(record) : value, out var head)
                ? head : null;

        private static bool ReadByteDomain(Expr guard, string name, SortedSet<byte> domain)
        {
            if (guard is Expr.Binary { Operator: ErlangOperators.OrElse } choice)
            {
                return ReadByteDomain(choice.Left, name, domain) && ReadByteDomain(choice.Right, name, domain);
            }

            return guard is Expr.Binary
            {
                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer number }
            } && tested.Name == name && number.Value >= byte.MinValue && number.Value <= byte.MaxValue
                && domain.Add((byte)number.Value);
        }

        private static bool ReadStateOutput(
            Expr.Tuple tuple,
            out Term[] literals,
            out Expr kind,
            out Expr data
        )
        {
            literals = new Term[tuple.Items.Count];
            kind = data = null!;
            if (tuple.Items is not [_, var tag, _, var field, ..])
            {
                return false;
            }

            kind = tag;
            data = field;
            for (int i = 0; i < literals.Length; i++)
            {
                if (i is not (1 or 3) && !TryFoldSourceConstant(tuple.Items[i], out literals[i]))
                {
                    return false;
                }
            }

            return true;
        }

        // A shared tag column can select several continuations. Preserve the
        // original version and data until the last row which may need them.
        private bool TryEmitBinaryStateChoices(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 2
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [var direct, var deferred, var literal, var guarded, var single, var general, var fallback]
                || direct.Patterns[0] is not Pattern.Tuple first || !HasTupleTag(first, out var tag)
                || first.Items is not [_, Pattern.Literal { Value: Integer primary }, Pattern.Tuple version, Pattern.Variable input, ..]
                || version.Items.Count == 0 || version.Items.Any(member => member is not Erlang.Pattern.Literal)
                || ReadClosedTuplePatternLiteral(version) is not { } expected
                || !function.Clauses.All(row => row.Patterns[0] is Pattern.Tuple tuple && tuple.Items.Count == first.Items.Count
                    && HasTupleTag(tuple, out var key) && key.Equals(tag) && tuple.Items.Skip(4).All(IsWildcard)))
            {
                return false;
            }

            IReadOnlyList<Pattern> Columns(Clause row) => ((Pattern.Tuple)row.Patterns[0]).Items;

            var domain = new SortedSet<byte>();
            if (function.Clauses.SkipLast(1).Any(row => !expected.Equals(ReadClosedTuplePatternLiteral(Columns(row)[2])))
                || IsWildcard(input) || Columns(deferred) is not [_, Pattern.Literal other, _, Pattern.Variable second, ..]
                || !primary.Equals(other.Value) || IsWildcard(second)
                || Columns(literal)[1] is not Pattern.Literal { Value: Integer pair }
                || Columns(guarded)[1] is not Pattern.Literal group || !pair.Equals(group.Value)
                || Columns(single)[1] is not Pattern.Literal { Value: Integer one }
                || primary.Value <= pair.Value || pair.Value <= one.Value
                || ReadBinaryLiteral(Columns(literal)[3]) is not [var leading, var trailing]
                || ReadBinaryLiteral(Columns(single)[3]) is not { } bytes
                || ReadConstantPairHead(literal) is not { } exact || ReadConstantPairHead(single) is not { } constant
                || Columns(guarded)[3] is not BitPattern
                {
                    Segments: [
                    { Value: Pattern.Variable unused, Specification: var start },
                    { Value: Pattern.Variable octet, Specification: var end }]
                }
                || !IsByte(start) || !IsByte(end) || guarded.Guard is not { } guard
                || !ReadByteDomain(guard, octet.Name, domain) || domain.Count < 2
                || ReadBinaryStateGuard(guarded) is not { } gate || !DistinctBindings(octet, gate.Alias)
                || !IsWildcard(unused) && !DistinctBindings(octet, gate.Alias, unused)
                || !ReadStateOutput(
                    gate.Output,
                    out var dynamicFields,
                    out var kind,
                    out var body
                )
                || !TryFoldSourceConstant(kind, out dynamicFields[1])
                || body is not Expr.Bits
                {
                    Segments: [
                    { Value: Expr.Literal { Value: Integer prefix } } initial, { Value: Expr.Variable part } suffix]
                } bits
                || !IsByte(initial) || !IsByte(suffix) || prefix.Value < byte.MinValue || prefix.Value > byte.MaxValue
                || part.Name != octet.Name
                || general.Guard is not null || Columns(general) is not [_, Pattern.Variable type, _, Pattern.Variable data, ..]
                || ReadBinaryStateGuard(general) is not { } common || !DistinctBindings(type, data, common.Alias)
                || !ReadStateOutput(
                    common.Output,
                    out var plain,
                    out var tagOutput,
                    out var dataOutput
                )
                || tagOutput is not Expr.Variable selected || selected.Name != type.Name
                || dataOutput is not Expr.Variable contents || contents.Name != data.Name
                || fallback.Guard is not null || !IsWildcard(fallback.Patterns[1])
                || Columns(fallback)[1] is not Pattern.Variable unknown || IsWildcard(unknown)
                || !Columns(fallback).Skip(2).All(IsWildcard)
                || ReadTupleSpine(fallback.Body, unknown.Name) is not { } mismatch
                || ReadStateDecision(direct, input.Name, false) is not { } immediate
                || ReadStateDecision(deferred, second.Name, true) is not { } delayed
                || !immediate.Parent.Equals(delayed.Parent) || !immediate.Payload.Equals(delayed.Payload)
                || !immediate.Tag.Equals(delayed.Tag) || immediate.Width != delayed.Width
                || immediate.Field != delayed.Field || !immediate.Counter.Equals(delayed.Counter))
            {
                return false;
            }

            int active = Label();
            int normal = Label();
            int retry = Label();
            int create = Label();
            int invoke = Label();
            int propagate = Label();
            int success = Label();
            int ordinary = Label();
            int binary = Label();
            int restore = Label();
            int build = Label();
            int fixedValue = Label();
            int resume = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                first.Items.Count
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 3);
            owner.EmitTuplePart(0, 3, 0);
            owner.EmitMembershipSelect(2, resume, [(one, fixedValue), (pair, binary), (primary, active)]);

            Mark(active);
            MatchVersion();
            EmitStateDecision(
                immediate,
                delayed,
                resume,
                invalid,
                normal,
                retry,
                create,
                invoke,
                propagate,
                success,
                ordinary
            );

            Mark(binary);
            MatchVersion();
            const int cursor = 4;
            const int value = cursor + 1;
            const int position = value + 1;
            owner.Op(StartBinaryMatch, LabelTag, resume);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, cursor);
            owner.Operand(XRegisterTag, cursor);
            EmitScanByte(cursor, value, resume);
            EmitScanKey(value, leading, restore);
            EmitBitMatchHeader(
                cursor,
                restore,
                6,
                ByteMatrixWidth,
                null
            );
            EmitFixedBitEquality(ByteMatrixWidth, trailing);
            Pair(exact);

            // Retry the variable second byte from the saved cursor even when
            // the failed fixed match has already advanced its input.
            Mark(restore);
            owner.Op(SetBinaryPosition, XRegisterTag, cursor);
            owner.Operand(XRegisterTag, position);
            EmitBitMatchHeader(
                cursor,
                resume,
                8,
                ByteMatrixWidth,
                null
            );
            EmitBitSegment(
                end,
                ByteMatrixWidth,
                value,
                XRegisterTag,
                value
            );
            EmitBinaryStateGuard(
                gate,
                cursor,
                resume,
                invalid
            );
            owner.EmitMembershipSelect(
                value,
                resume,
                domain.Select(number => ((Term)Term.I(number), build)),
                IntegerTypeBits,
                (byte.MinValue, byte.MaxValue)
            );
            Mark(build);
            var at = location;
            owner.EmitArithmeticLine(bits.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                position,
                ByteMatrixWidth * 2,
                0,
                bits.Segments.Count,
                dynamicFields.Length + 4
            );
            owner.EmitBinarySegmentPrefix(
                BinaryStringSegment,
                0,
                ByteMatrixWidth,
                BitByteOrders.Big
            );
            owner.Operand(BeamWire.UnsignedTag, owner.InternBinaryString([(byte)prefix.Value]));
            owner.LiteralOperand(Term.I(1));
            owner.EmitBinarySegmentPrefix(
                BitSegmentTypes.Integer,
                bits.Segments.Count,
                suffix.Unit,
                suffix.Endian
            );
            owner.EmitTypedRegister(
                value,
                IntegerTypeBits,
                domain.Min,
                domain.Max
            );
            owner.LiteralOperand(Term.I(ByteMatrixWidth));
            Construct(dynamicFields, false);

            Mark(fixedValue);
            Exact(3, expected, invalid);
            Exact(0, new BitString(bytes), resume);
            Pair(constant);

            Mark(resume);
            Exact(3, expected, invalid);
            EmitBinaryStateGuard(
                common,
                3,
                invalid,
                invalid
            );
            EmitOwnedRecordHeap(plain.Length + 4, 3);
            Construct(plain, true);

            Mark(invalid);
            EmitTupleSpine(
                mismatch,
                2,
                3,
                0
            );

            return true;

            void MatchVersion()
            {
                EmitTupleArityGuard(3, version.Items.Count, resume);
                for (int index = 0; index < version.Items.Count; index++)
                {
                    owner.EmitTuplePart(3, index, 4);
                    Exact(4, ((Pattern.Literal)version.Items[index]).Value, resume);
                }
            }

            void Exact(int register, Term literalValue, int target)
            {
                owner.Op(ExactEqualTest, LabelTag, target);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(literalValue);
            }

            void Construct(Term[] fields, bool useInput)
            {
                owner.EmitTupleHeader(XRegisterTag, fields.Length);
                for (int index = 0; index < fields.Length; index++)
                {
                    if (index == 3 || index == 1 && useInput)
                    {
                        owner.Operand(XRegisterTag, index == 3 ? 0 : 2);
                    }
                    else
                    {
                        owner.LiteralOperand(fields[index]);
                    }
                }

                Pair(null);
            }

            void Pair(Term? literalValue)
            {
                if (literalValue is not null)
                {
                    EmitOwnedRecordHeap(3, 2);
                }

                owner.EmitTupleHeader(XRegisterTag, 2);
                if (literalValue is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(literalValue);
                }

                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }
        }

        private sealed record StatePartition(
            Atom Key,
            Atom Tag,
            int Arity,
            Dictionary<string, int> Bindings,
            int Test,
            Term? Expected
        );

        private sealed record DerivedStateValue(
            Expr.Call Measure,
            Expr.Call Select,
            Expr.Call Create,
            Term Mode,
            int Selector,
            int Input,
            Atom Destination
        );

        private sealed record StateWriteRow(
            Term Discriminator,
            Atom Parent,
            Atom Counter,
            Expr.Binary Advance,
            Expr.Call Finish,
            Term? Header,
            Term Context,
            StatePartition? Condition,
            StatePartition? Payload = null,
            Atom? Cached = null,
            DerivedStateValue? Derived = null,
            Expr.Call? Convert = null,
            int First = 0,
            int Last = 0
        );

        // A tag test establishes all the projection bounds. Refuse repeated
        // variables and more than one constant equality in a partition.
        private static StatePartition? ReadStatePartition(Atom key, Pattern.Tuple tuple, List<Pattern.Variable> bindings)
        {
            if (tuple.Items is not [Pattern.Literal { Value: Atom tag }, ..])
            {
                return null;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            int test = 0;
            Term? expected = null;
            for (int field = 1; field < tuple.Items.Count; field++)
            {
                var pattern = tuple.Items[field];
                if (IsWildcard(pattern))
                {
                    continue;
                }

                if (pattern is Pattern.Variable variable)
                {
                    if (!fields.TryAdd(variable.Name, field))
                    {
                        return null;
                    }

                    bindings.Add(variable);
                    continue;
                }

                if (expected is not null)
                {
                    return null;
                }

                test = field;
                if (pattern is Pattern.Literal literal)
                {
                    expected = literal.Value;
                }
                else if (ReadBinaryLiteral(pattern) is { } bytes)
                {
                    expected = new BitString(bytes);
                }
                else
                {
                    return null;
                }
            }

            return new(
                key,
                tag,
                tuple.Items.Count,
                fields,
                test,
                expected
            );
        }

        private StateWriteRow? ReadStateWriteRow(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Pattern.Variable tag, Pattern.Variable data, Pattern.Literal discriminator, AliasPattern root]
                }
                || !TryReadPatternAlias(root, out var outer, out var shape)
                || shape is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom parent }, Value: AliasPattern child }] }
                || !TryReadPatternAlias(child, out var inner, out var tree) || tree is not MapPattern state)
            {
                return null;
            }

            IReadOnlyList<Expr> items = row.Body is Expr.Sequence sequence ? sequence.Items : [row.Body];
            if (items is not [.., Expr.Tuple
                {
                    Items: [
                Expr.Call { DynamicRemote: false, Arguments: [var header, var context, Expr.Variable result] } finish,
                Expr.Map
                    {
                        Base: Expr.Variable basis, Fields: [
                            {
                                Exact: true, Key: Expr.Literal { Value: Atom destination },
                                Value: Expr.Map
                                {
                                    Base: Expr.Variable source, Fields: [
                                    {
                                        Exact: true, Key: Expr.Literal { Value: Atom counter },
                                        Value: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Plus, Left: Expr.Variable current, Right: Expr.Literal { Value: Integer }
                                        } advance
                                    }, ..]
                                } update
                            }]
                    }]
                }]
                || !parent.Equals(destination) || outer.Name != basis.Name || inner.Name != source.Name
                || !TryFoldSourceConstant(context, out var metadata))
            {
                return null;
            }

            var bound = new List<Pattern.Variable> { tag, data, outer, inner };
            var keys = new HashSet<Atom>();
            StatePartition? condition = null;
            StatePartition? payload = null;
            Atom? cached = null;
            string? handle = null;
            foreach (var field in state.Fields)
            {
                if (field.Key is not Expr.Literal { Value: Atom key } || !keys.Add(key))
                {
                    return null;
                }

                if (field.Value is Pattern.Variable value)
                {
                    bound.Add(value);
                    if (key.Equals(counter))
                    {
                        if (value.Name != current.Name)
                        {
                            return null;
                        }
                    }
                    else if (cached is null)
                    {
                        cached = key;
                        handle = value.Name;
                    }
                    else
                    {
                        return null;
                    }
                }
                else if (!key.Equals(counter) && field.Value is Pattern.Tuple tuple
                    && ReadStatePartition(key, tuple, bound) is { } partition)
                {
                    if (partition.Expected is null && payload is null)
                    {
                        payload = partition;
                    }
                    else if (partition.Expected is not null && condition is null)
                    {
                        condition = partition;
                    }
                    else
                    {
                        return null;
                    }
                }
                else
                {
                    return null;
                }
            }

            if (!keys.Contains(counter) || !DistinctBindings(bound.ToArray()))
            {
                return null;
            }

            var plan = new StateWriteRow(
                discriminator.Value,
                parent,
                counter,
                advance,
                finish,
                null,
                metadata,
                condition
            );
            if (items.Count == 1)
            {
                return condition is not null && payload is null && cached is null && update.Fields.Count == 1
                    && header is Expr.Variable input && input.Name == tag.Name && result.Name == data.Name ? plan : null;
            }

            if (payload is null || items is not [
                Expr.Match { Pattern: Pattern.Variable list, Value: Expr.List { Tail: null } args },
                ..,
                Expr.Match
                {
                    Pattern: Pattern.Variable output, Value: Expr.Call
                    {
                        DynamicRemote: false, Arguments: [
                            Expr.Variable resource, Expr.Variable packed, Expr.Variable index,
                            Expr.Variable first, Expr.Variable last]
                    } convert
                }, _]
                || !MatchesVariables(args.Items, data, tag) || packed.Name != list.Name || index.Name != current.Name
                || !payload.Bindings.TryGetValue(first.Name, out int prefix)
                || !payload.Bindings.TryGetValue(last.Name, out int suffix)
                || output.Name != result.Name || !TryFoldSourceConstant(header, out var kind))
            {
                return null;
            }

            plan = plan with { Header = kind, Payload = payload, Convert = convert, First = prefix, Last = suffix };
            if (items.Count == 3)
            {
                return condition is null && cached is not null && handle == resource.Name && update.Fields.Count == 1
                    && DistinctBindings([.. bound, list, output]) ? plan with { Cached = cached } : null;
            }

            if (cached is not null || condition is null || items is not [
                _,
                Expr.Match
                {
                    Pattern: Pattern.Variable mode,
                    Value: Expr.Call
                    {
                        DynamicRemote: false,
                        Arguments: [
                            Expr.Variable choice,
                            Expr.Call { Function: AutoImportNames.ByteSize, Arguments: [Expr.Variable measured] } size]
                    } select
                },
                Expr.Match
                {
                    Pattern: Pattern.Variable fresh,
                    Value: Expr.Call
                    {
                        DynamicRemote: false,
                        Arguments: [Expr.Variable selected, Expr.Variable inputKey, Expr.Variable length, var flag]
                    } create
                }, _, _]
                || !condition.Bindings.TryGetValue(choice.Name, out int selector)
                || !payload.Bindings.TryGetValue(measured.Name, out int part) || !owner.ResolvesErlangBif(size)
                || selected.Name != mode.Name || inputKey.Name != measured.Name || length.Name != last.Name
                || !TryFoldSourceConstant(flag, out var option) || resource.Name != fresh.Name
                || update.Fields is not [_, { Exact: false, Key: Expr.Literal { Value: Atom add }, Value: Expr.Variable saved }]
                || saved.Name != fresh.Name || add.Equals(counter) || !DistinctBindings([.. bound, list, mode, fresh, output]))
            {
                return null;
            }

            return plan with
            {
                Derived = new(
                    size,
                    select,
                    create,
                    option,
                    selector,
                    part,
                    add
                )
            };
        }

        private bool TryEmitSharedStateWrites(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 4 || function.Clauses.Count < 2
                || !CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            var rows = new List<StateWriteRow>();
            foreach (var clause in function.Clauses)
            {
                if (ReadStateWriteRow(clause) is not { } row
                    || rows.Count != 0 && (!rows[0].Parent.Equals(row.Parent) || !rows[0].Counter.Equals(row.Counter)
                        || !rows[0].Discriminator.Equals(row.Discriminator)))
                {
                    return false;
                }

                rows.Add(row);
            }

            // The common literal column may be skipped only for a closed
            // function with a proven singleton on every incoming edge.
            var shared = rows[0];
            if (!HasOnlyLocalCalls(function, function.Arity, SuppliesDiscriminator))
            {
                return false;
            }

            const int root = 3;
            const int child = root + 1;
            const int counter = child + 1;
            EmitMapTest(root, failure);
            EmitKnownMapFields(
                XRegisterTag,
                root,
                failure,
                (shared.Parent, XRegisterTag, child)
            );
            EmitMapTest(child, failure);
            EmitKnownMapFields(
                XRegisterTag,
                child,
                failure,
                (shared.Counter, XRegisterTag, counter)
            );
            for (int index = 0; index < rows.Count; index++)
            {
                bool last = index + 1 == rows.Count;
                int next = last ? failure : Label();
                EmitStateWriteRow(
                    rows[index],
                    next,
                    child,
                    counter
                );
                if (!last)
                {
                    Mark(next);
                }
            }

            return true;

            bool SuppliesDiscriminator(FunctionDefinition caller, Expr.Call call)
            {
                if (TryFoldSourceConstant(call.Arguments[2], out var direct))
                {
                    return shared.Discriminator.Equals(direct);
                }

                return call.Arguments[2] is Expr.Variable argument && caller.Clauses.Any(clause =>
                    clause.Body is Expr.Sequence
                    {
                        Items: [
                        .., Expr.Match { Pattern: Pattern.Variable bound, Value: var source }, var tail]
                    }
                    && ReferenceEquals(call, tail) && bound.Name == argument.Name
                    && TryFoldSourceConstant(source, out var value) && shared.Discriminator.Equals(value));
            }
        }

        private void EmitStateWriteRow(
            StateWriteRow row,
            int failure,
            int child,
            int counter
        )
        {
            var keys = new[] { row.Cached, row.Payload?.Key, row.Condition?.Key }.OfType<Atom>().OrderBy(k => k, MapKeyOrder).ToArray();

            int Register(Atom key) => counter + 1 + Array.IndexOf(keys, key);
            int live = counter + 1 + keys.Length;
            EmitKnownMapFields(
                XRegisterTag,
                child,
                failure,
                keys.Select(key => (key, XRegisterTag, Register(key))).ToArray()
            );
            foreach (var part in new[] { row.Payload, row.Condition }.OfType<StatePartition>().OrderBy(p => p.Key, MapKeyOrder))
            {
                int source = Register(part.Key);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    source,
                    part.Tag,
                    part.Arity
                );
                if (part.Expected is not null)
                {
                    int target = row.Derived is null ? source : live;
                    owner.EmitTuplePart(source, part.Test, target);
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, target);
                    owner.LiteralOperand(part.Expected);
                }
            }

            // The child, its counter and the parent survive the final call.
            // A newly constructed resource survives as well, for insertion
            // alongside the exact update. Do not allocate on a failed row.
            const int baseFrame = 3;
            const int twoCells = 4;
            int frame = baseFrame;
            var at = location;
            if (row.Derived is { } derived)
            {
                int payload = Register(row.Payload!.Key);
                EmitOwnedRecordHeap(twoCells, live);
                owner.EmitTuplePart(payload, derived.Input, 2);
                Pack(0);
                at = EmitUntypedStateSize(
                    derived.Measure,
                    XRegisterTag,
                    2,
                    live
                );
                const int temporaries = 4;
                EmitFrameAllocation(live, baseFrame + temporaries);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, 1);
                SaveOutgoingX(2, 2);
                SaveOutgoingX(payload, 3);
                SaveState(temporaries);
                owner.EmitTuplePart(Register(row.Condition!.Key), derived.Selector, 0);
                at = EmitBranchCall(derived.Select, at);
                EmitSavedStateField(3, row.Last, 0);
                ReloadOutgoingY(0, 2);
                owner.EmitConstant(derived.Mode, 3);
                ReloadOutgoingY(2, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, baseFrame + temporaries - 1);
                at = EmitBranchCall(derived.Create, at);
                EmitSavedRecordField(2, row.First, 3);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(3, 2);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(1, 4);
                frame++;
                EmitRangeTrim(2, frame);
            }
            else if (row.Cached is { } existing)
            {
                int payload = Register(row.Payload!.Key);
                EmitFrameAllocation(live, baseFrame, twoCells);
                SaveState(0);
                Pack(1);
                owner.EmitTuplePart(payload, row.First, 3);
                owner.EmitTuplePart(payload, row.Last, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    counter,
                    XRegisterTag,
                    2
                );
                owner.MoveToX0(XRegisterTag, Register(existing));
            }
            else
            {
                EmitFrameAllocation(counter + 1, baseFrame);
                SaveState(0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(row.Context, 1);
            }

            if (row.Convert is { } convert)
            {
                at = EmitBranchCall(convert, at);
                owner.EmitConstant(row.Context, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(row.Header!, 0);
            }

            at = EmitBranchCall(row.Finish, at);
            EmitStateAdvance(row.Advance, frame - baseFrame, at);
            int map = frame - 2;
            int tag = YRegisterTag;
            if (row.Derived is { } added)
            {
                EmitStatePut(
                    false,
                    tag,
                    map,
                    2,
                    2,
                    added.Destination,
                    YRegisterTag,
                    0
                );
                tag = XRegisterTag;
                map = 2;
            }

            EmitStatePut(
                true,
                tag,
                map,
                row.Derived is null ? 2 : 3,
                1,
                row.Counter,
                XRegisterTag,
                1
            );
            EmitStatePut(
                true,
                YRegisterTag,
                frame - 1,
                2,
                1,
                row.Parent,
                XRegisterTag,
                1
            );
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(frame);

            void SaveState(int start)
            {
                SaveOutgoingX(counter, start);
                SaveOutgoingX(child, start + 1);
                SaveOutgoingX(child - 1, start + 2);
            }

            void Pack(int destination)
            {
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    null,
                    0,
                    0
                );
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    destination
                );
            }
        }

        private void EmitStatePut(
            bool exact,
            int sourceTag,
            int source,
            int live,
            int target,
            Atom key,
            int valueTag,
            int value
        )
        {
            EmitMapInstruction(
                exact,
                0,
                source,
                live,
                1,
                target,
                sourceTag: sourceTag
            );
            owner.LiteralOperand(key);
            owner.Operand(valueTag, value);
        }

        private void EmitStateAdvance(Expr.Binary operation, int slot, BeamSourceLocation previous)
        {
            owner.EmitArithmeticLine(operation.SourceLine, ref previous);
            EmitCheckedArithmetic(operation.Operator, 1);
            owner.Operand(YRegisterTag, slot);
            owner.LiteralOperand(((Expr.Literal)operation.Right).Value);
            owner.Operand(XRegisterTag, 1);
        }

        private BeamSourceLocation EmitUntypedStateSize(
            Expr.Call size,
            int tag,
            int input,
            int live
        )
        {
            owner.EmitCallLine(size, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
            owner.Operand(tag, input);
            owner.Operand(XRegisterTag, 1);

            return CallLocation(size, location);
        }

        private void EmitSavedStateField(int source, int field, int destination)
        {
            owner.Op(GetTupleElement, YRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, field);
            owner.Operand(YRegisterTag, destination);
        }

        private bool HasStructuralMapArgument(FunctionDefinition function, int argument) =>
            owner.HasMapEntryFact((function.Name, function.Arity), argument)
            || ProvesStructuralValue(function, argument, new MapShape());

        // A map alias in a successful head pattern is stronger than a
        // bare parameter. Propagate it only across closed, unshadowed calls.
        private bool HasMatchedMapInput(FunctionDefinition target, int column) =>
            HasStructuralMapArgument(target, column)
            || HasOnlyLocalCalls(
                target,
                target.Arity,
                (caller, call) =>
                call.Arguments[column] is Expr.Variable input
                && caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                    && row.Patterns.Any(pattern => BindsMap(pattern, input.Name)))
            );

        private static bool BindsMap(Pattern pattern, string name)
        {
            if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var shape))
            {
                if (binding.Name == name && shape is MapPattern)
                {
                    return true;
                }

                pattern = shape;
            }

            return pattern switch
            {
                MapPattern map => map.Fields.Any(field => BindsMap(field.Value, name)),
                Pattern.Tuple tuple => tuple.Items.Any(item => BindsMap(item, name)),
                _ => false
            };
        }

        // A chain of tuple constructors with the dynamic value in the
        // final position needs just one heap check and one result register.
        private static List<Term[]>? ReadTupleSpine(Expr result, string input)
        {
            var frames = new List<Term[]>();
            while (true)
            {
                if (result is Expr.RecordConstruction record)
                {
                    result = RecordExpressions.Create(record);
                }

                if (result is not Expr.Tuple { Items: [.., var tail] } tuple)
                {
                    return frames.Count != 0 && result is Expr.Variable last && last.Name == input ? frames : null;
                }

                if (ReadConstantArguments(tuple.Items.SkipLast(1)) is not { } constants)
                {
                    return null;
                }

                frames.Add(constants);
                result = tail;
            }
        }

        private void EmitTupleSpine(
            List<Term[]> frames,
            int input,
            int live,
            int frame
        )
        {
            EmitOwnedRecordHeap(frames.Sum(row => row.Length + 2), live);
            for (int index = frames.Count - 1; index >= 0; index--)
            {
                Term[] row = frames[index];
                owner.EmitTupleHeader(XRegisterTag, row.Length + 1);
                foreach (Term constant in row)
                {
                    owner.LiteralOperand(constant);
                }

                owner.Operand(XRegisterTag, input);
                input = 0;
            }

            if (frame == 0)
            {
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitFrameReturn(frame);
            }
        }

        private bool TryEmitNestedMapContinuation(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.Arity >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable root, AliasPattern alias, .., Pattern.Variable extra],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Call call },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable changed, Value: Expr.Map
                            {
                                Base: Expr.Variable child, Fields: [
                                    { Exact: false, Key: Expr.Literal { Value: Atom key }, Value: Expr.Variable data }]
                            } inner
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Map
                            {
                                Base: Expr.Variable original, Fields: [
                                    {
                                        Exact: false, Key: Expr.Literal { Value: Atom outerKey }, Value: Expr.Map
                                        {
                                            Base: Expr.Variable source, Fields: [
                                            { Exact: true, Key: Expr.Literal { Value: Atom updatedKey }, Value: Expr.Variable replacement },
                                            { Exact: false, Key: Expr.Literal { Value: Atom additionalKey }, Value: Expr.Variable added }
                                        ]
                                        } middle
                                    }
                                ]
                            }
                        },
                            Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Less, Left: Expr.Variable tested,
                                    Right: Expr.Literal { Value: Integer limit }
                                }, Body: var below
                            },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var above }
                            ]
                        }
                        ]
                    }
                } row]
                || !TryReadPatternAlias(alias, out var map, out var shape)
                || shape is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: Pattern.Variable part }] }
                || field.Equals(additionalKey) || !field.Equals(updatedKey)
                || child.Name != part.Name || data.Name != value.Name || original.Name != root.Name
                || source.Name != map.Name || replacement.Name != changed.Name || added.Name != extra.Name
                || tested.Name != value.Name || !HasOrdinaryClosedTryTarget(call)
                || call.Arguments.Count + 3 != function.Arity
                || ReadTupleSpine(below, value.Name) is not { } rejected
                || ReadTupleSpine(above, result.Name) is not { } accepted)
            {
                return false;
            }

            var parameters = row.Patterns.Skip(2).SkipLast(1).OfType<Pattern.Variable>().ToArray();
            if (!MatchesVariables(call.Arguments, parameters)
                || !DistinctBindings([root, map, part, .. parameters, extra, value, changed, result])
                || !HasMatchedMapInput(function, 0) || !HasMatchedMapInput(function, 1))
            {
                return false;
            }

            int success = Label();
            int invalid = Label();
            int projection = function.Arity;
            EmitKnownMapFields(
                XRegisterTag,
                1,
                failure,
                (field, XRegisterTag, projection)
            );
            const int frame = 4;
            EmitFrameAllocation(projection + 1, frame);
            SaveOutgoingX(projection, 0);
            SaveOutgoingX(function.Arity - 1, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.EmitOrderedTailMoves(parameters.Select((_, index) => (index, index + 2)).ToList(), []);
            owner.EmitCallLine(call, location);
            Call(null, call.Function, call.Arguments.Count);

            // The extracted child need not be a map. Check it after the
            // call, before either result branch, and keep the original
            // value for badmap. Distinct keys permit grouping associations
            // ahead of the exact write without hiding a missing key.
            owner.Op(IsMap, LabelTag, invalid);
            owner.Operand(YRegisterTag, 0);
            Put(
                key,
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                1,
                1
            );
            Put(
                additionalKey,
                YRegisterTag,
                2,
                YRegisterTag,
                1,
                2,
                2
            );
            owner.EmitLine(new(middle.FailureSourceFile ?? location.File, middle.FailureSourceLine));
            Put(
                field,
                XRegisterTag,
                2,
                XRegisterTag,
                1,
                3,
                1,
                true
            );
            Put(
                outerKey,
                YRegisterTag,
                3,
                XRegisterTag,
                1,
                2,
                1
            );

            owner.Op(IsLess, LabelTag, success);
            EmitNumericCallOperand(call);
            owner.LiteralOperand(limit);
            EmitTupleSpine(
                rejected,
                0,
                1,
                frame
            );
            Mark(success);
            EmitTupleSpine(
                accepted,
                1,
                2,
                frame
            );
            Mark(invalid);
            EmitNestedBadMap(inner, 0, frame);

            return true;

            void Put(
                Atom name,
                int sourceTag,
                int basis,
                int tag,
                int operand,
                int live,
                int destination,
                bool exact = false
            )
            {
                EmitMapInstruction(
                    exact,
                    0,
                    basis,
                    live,
                    1,
                    destination,
                    sourceTag: sourceTag
                );
                owner.LiteralOperand(name);
                owner.Operand(tag, operand);
            }
        }

        private void EmitNumericCallOperand(Expr.Call call)
        {
            if (localFunctions[(call.Function, call.Arguments.Count)].Clauses.All(clause =>
                (clause.Body is Expr.Sequence { Items: [.., var last] } ? last : clause.Body)
                    is Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus or ErlangOperators.Multiply }))
            {
                owner.EmitTypedRegister(0, NumberTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
        }

        private void EmitNestedBadMap(Expr.Map inner, int slot, int frame)
        {
            EmitBadMapTuple(slot, YRegisterTag);
            owner.EmitLine(new(inner.FailureSourceFile ?? location.File, inner.FailureSourceLine));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, frame);
        }

        // The result arity is sufficient only if every other return
        // alternative has a different arity. The selected fields then
        // inherit the byte domain and binary facts of the producer.
        private bool TryEmitVariantMapContinuation(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null,
                        Patterns: [Pattern.Variable root, AliasPattern alias, Pattern.Variable limit,
                        Pattern.Variable serial, Pattern.Variable input, Pattern.Variable extra],
                        Body: Expr.Case
                        {
                            Value: Expr.Match
                            {
                                Pattern: Pattern.Variable packet,
                                Value: Expr.Call { Arguments: [Expr.Variable data] } read
                            },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple special], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Pattern.Variable moved, Value: Expr.Map
                                        {
                                            Base: Expr.Variable before, Fields: [
                                                {
                                                    Exact: false, Key: Expr.Literal { Value: Atom branchKey }, Value: Expr.Map
                                                    {
                                                        Base: Expr.Variable source, Fields: [
                                                        { Exact: false, Key: Expr.Literal { Value: Atom counter }, Value: Expr.Binary advance }]
                                                    }
                                                }
                                    ]
                                        }
                                    },
                                Expr.Tuple { Items: [Expr.Variable kept, Expr.Variable movedResult] }
                            ]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple ordinary], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Pattern.Variable balance, Value: Expr.Call
                                        { Arguments: [Expr.Variable start, Expr.Variable content] } cost
                                    },
                                Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Less, Left: Expr.Variable used,
                                                Right: Expr.Literal { Value: Integer floor }
                                            }, Body: var negative
                                        },
                                        {
                                            Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                            Body: Expr.Sequence
                                            {
                                                Items: [
                                            Expr.Match
                                                {
                                                    Pattern: Pattern.Variable changed, Value: Expr.Map
                                                    {
                                                        Base: Expr.Variable child, Fields: [
                                                            { Exact: false, Key: Expr.Literal { Value: Atom key }, Value: Expr.Variable remaining }
                                                ]
                                                    } inner
                                                },
                                            Expr.Match
                                                {
                                                    Pattern: Pattern.Variable updated, Value: Expr.Map
                                                    {
                                                        Base: Expr.Variable middle, Fields: [
                                                        { Exact: false, Key: Expr.Literal { Value: Atom seq }, Value: Expr.Binary increment },
                                                        { Exact: false, Key: Expr.Literal { Value: Atom field }, Value: Expr.Variable selected },
                                                        { Exact: false, Key: Expr.Literal { Value: Atom other }, Value: Expr.Variable added }
                                                ]
                                                    }
                                                },
                                            Expr.Match
                                                {
                                                    Pattern: Pattern.Variable finished, Value: Expr.Map
                                                    {
                                                        Base: Expr.Variable parent, Fields: [
                                                            { Exact: false, Key: Expr.Literal { Value: Atom outer }, Value: Expr.Variable complete }
                                                ]
                                                    }
                                                },
                                            Expr.Tuple
                                                {
                                                    Items: [Expr.RecordUpdate
                                                    {
                                                        Value: Expr.Variable record,
                                                        Fields: [{ Index: var index, Value: var flag }]
                                                    } write, Expr.Variable result]
                                                }
                                        ]
                                            }
                                        }
                                ]
                                    }
                            ]
                                }
                            },
                            { Guard: null, Patterns: [Pattern.Tuple fallback], Body: var rejected }
                        ]
                        }
                    }]
                || !TryReadPatternAlias(alias, out var map, out var shape)
                || shape is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom required }, Value: Pattern.Variable part }] }
                || !HasOrdinaryClosedTryTarget(read) || data.Name != input.Name
                || ReadSharedMeasuredPrefix(localFunctions[(read.Function, 1)]) is not { } plan
                || plan.Rejected is not TupleTerm alternate || plan.Packet.Items is not [Expr.Literal { Value: Atom tag }, ..]
                || plan.ErrorArity == plan.Packet.Items.Count || alternate.Items.Count == plan.Packet.Items.Count
                || write.Arity != plan.Packet.Items.Count || write.Name != tag.Name
                || !TryFoldSourceConstant(flag, out var replacement)
                || !HasOrdinaryClosedTryTarget(cost) || start.Name != limit.Name
                || !required.Equals(field) || seq.Equals(field) || seq.Equals(other) || field.Equals(other)
                || before.Name != root.Name || parent.Name != root.Name || source.Name != map.Name || middle.Name != map.Name
                || child.Name != part.Name || selected.Name != changed.Name || added.Name != extra.Name
                || used.Name != balance.Name || remaining.Name != balance.Name || complete.Name != updated.Name
                || kept.Name != packet.Name || record.Name != packet.Name || result.Name != finished.Name
                || movedResult.Name != moved.Name || !IsAddition(advance, serial.Name) || !IsAddition(increment, serial.Name)
                || ReadTupleSpine(negative, balance.Name) is not { } shortfall)
            {
                return false;
            }

            int kindIndex = plan.Packet.Items.ToList().FindIndex(value => value is Expr.Variable variable && variable.Name == plan.Kind);
            int payloadIndex = plan.Packet.Items.ToList().FindIndex(value => value is Expr.Variable variable && variable.Name == plan.Payload);
            if (kindIndex < 1 || payloadIndex < 1
                || !Matches(special, true) || !Matches(ordinary, true) || !Matches(fallback, false)
                || special.Items[kindIndex] is not Pattern.Literal { Value: Integer first }
                || ordinary.Items[kindIndex] is not Pattern.Literal { Value: Integer second }
                || first.Equals(second) || !InDomain(first) || !InDomain(second)
                || special.Items[payloadIndex] is not BitPattern
                {
                    Segments: [
                    { Value: Pattern.Literal { Value: Integer lead }, Specification: var spec },
                    {
                        Value: Pattern.Variable skip, Specification:
                        {
                            Type: BitSegmentTypes.Binary,
                            Unit: BitSyntaxDefaults.BinaryUnit, Size: null
                        }
                    }
                ]
                } || spec is not { Type: BitSegmentTypes.Integer, Signed: false, Unit: BitSyntaxDefaults.NumericUnit }
                || FixedSize(spec) != BitSyntaxDefaults.BinaryUnit || lead.Value < 0 || lead.Value > byte.MaxValue
                || ordinary.Items[payloadIndex] is not Pattern.Variable body || content.Name != body.Name
                || fallback.Items[kindIndex] is not Pattern.Variable kind
                || ReadTupleSpine(rejected, kind.Name) is not { } unknown
                || !DistinctBindings(
                    root,
                    map,
                    limit,
                    serial,
                    input,
                    extra,
                    part,
                    packet,
                    body,
                    balance,
                    changed,
                    updated,
                    finished
                )
                || !DistinctBindings(
                    root,
                    map,
                    limit,
                    serial,
                    input,
                    extra,
                    part,
                    packet,
                    moved
                )
                || !IsWildcard(skip) && !DistinctBindings(
                    root,
                    map,
                    limit,
                    serial,
                    input,
                    extra,
                    part,
                    packet,
                    moved,
                    skip
                )
                || !DistinctBindings(
                    root,
                    map,
                    limit,
                    serial,
                    input,
                    extra,
                    part,
                    packet,
                    kind
                )
                || !HasMatchedMapInput(function, 0) || !HasMatchedMapInput(function, 1))
            {
                return false;
            }

            const int frame = 7;
            int charge = Label();
            int resume = Label();
            int invalid = Label();
            int check = Label();
            int unexpected = Label();
            int failed = Label();
            EmitKnownMapFields(
                XRegisterTag,
                1,
                failure,
                (field, XRegisterTag, 6)
            );
            EmitFrameAllocation(7, frame);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(6, 1);
            SaveOutgoingX(5, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(1, 5);
            SaveOutgoingX(0, 6);
            owner.MoveToX0(XRegisterTag, 4);
            owner.EmitCallLine(read, location);
            Call(null, read.Function, 1);
            SaveOutgoingX(0, 0);
            owner.Op(TestArity, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, write.Arity);
            owner.EmitTuplePart(0, kindIndex, 0);
            owner.EmitTuplePart(
                0,
                payloadIndex,
                1,
                YRegisterTag
            );
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                plan.Accepted.Min,
                plan.Accepted.Max
            );
            owner.Operand(LabelTag, unexpected);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            foreach (var (value, label) in new[] { (first, check), (second, charge) }.OrderBy(pair => pair.Item1.Value))
            {
                owner.LiteralOperand(value);
                owner.Operand(LabelTag, label);
            }

            Mark(charge);
            ReloadOutgoingY(4, 0);
            EmitFrameInitialization(4, 5);
            owner.EmitCallLine(cost, location);
            Call(null, cost.Function, 2);
            owner.Op(IsLess, LabelTag, resume);
            EmitNumericCallOperand(cost);
            owner.LiteralOperand(floor);
            EmitTupleSpine(
                shortfall,
                0,
                1,
                frame
            );

            Mark(resume);
            owner.Op(IsMap, LabelTag, invalid);
            owner.Operand(YRegisterTag, 1);
            WriteMap(1, 1, (key, XRegisterTag, 0));
            Advance(increment, 1);
            WriteMap(
                5,
                2,
                (seq, XRegisterTag, 1),
                (field, XRegisterTag, 0),
                (other, YRegisterTag, 2)
            );
            WriteMap(6, 1, (outer, XRegisterTag, 0));
            EmitOwnedRecordHeap(write.Arity + 4, 1);
            EmitSingleRecordWrite(
                write.Arity,
                index,
                YRegisterTag,
                0,
                XRegisterTag,
                1,
                RecordCopyHint,
                () => owner.LiteralOperand(replacement)
            );
            Pair(XRegisterTag, 1);

            Mark(invalid);
            EmitNestedBadMap(inner, 1, frame);

            Mark(check);
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            const int minimumOperands = 3;
            const int equalityOperands = 4;
            EmitBitMatchHeader(
                1,
                unexpected,
                minimumOperands + equalityOperands,
                BitSyntaxDefaults.BinaryUnit,
                BitSyntaxDefaults.BitStringUnit
            );
            EmitFixedBitEquality(BitSyntaxDefaults.BinaryUnit, lead.Value);
            Advance(advance, 0);
            WriteMap(5, 1, (counter, XRegisterTag, 0));
            WriteMap(6, 1, (branchKey, XRegisterTag, 0));
            EmitOwnedRecordHeap(3, 1);
            Pair(YRegisterTag, 0);
            Mark(unexpected);
            EmitTupleSpine(
                unknown,
                0,
                1,
                frame
            );
            Mark(failed);
            owner.EmitCallLine(read, location);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;

            static bool IsAddition(Expr.Binary expression, string name) =>
                expression is { Operator: ErlangOperators.Plus, Left: Expr.Variable variable, Right: Expr.Literal { Value: Integer } }
                && variable.Name == name;

            bool Matches(Pattern.Tuple tuple, bool hasBody) =>
                tuple.Items.Count == write.Arity && tuple.Items[0] is Pattern.Literal literal && tag.Equals(literal.Value)
                && tuple.Items.Select((member, i) => i == 0 || i == kindIndex || hasBody && i == payloadIndex || IsWildcard(member)).All(valid => valid);

            bool InDomain(Integer number) =>
                number.Value >= byte.MinValue && number.Value <= byte.MaxValue && plan.Accepted.Contains((int)number.Value);

            void Advance(Expr.Binary operation, int live)
            {
                var at = location;
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitCheckedArithmetic(operation.Operator, live);
                owner.Operand(YRegisterTag, 3);
                owner.LiteralOperand(((Expr.Literal)operation.Right).Value);
                owner.Operand(XRegisterTag, live);
            }

            void WriteMap(int sourceSlot, int live, params (Atom Key, int Tag, int Index)[] fields)
            {
                EmitMapInstruction(
                    false,
                    0,
                    sourceSlot,
                    live,
                    fields.Length,
                    sourceTag: YRegisterTag
                );
                foreach (var value in fields.OrderBy(item => item.Key, MapKeyOrder))
                {
                    owner.LiteralOperand(value.Key);
                    owner.Operand(value.Tag, value.Index);
                }
            }

            void Pair(int sourceTag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(sourceTag, register);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            }
        }

        private void EmitStructuralMapRead(int key, int map, int destination)
        {
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapGet, 2));
            owner.Operand(XRegisterTag, key);
            owner.EmitTypedRegister(map, MapTypeBits);
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitRecordConsMapUpdate(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable head, var alias],
                        Body: Expr.RecordUpdate
                        {
                            Value: Expr.Variable original, Fields: [
                            {
                                Value: Expr.Call
                                {
                                    Module: MapModuleNames.Module, Function: MapModuleNames.Put, DynamicRemote: false,
                                    Arguments: [Expr.Variable index, Expr.List
                                    {
                                        Items: [Expr.Variable item], Tail: Expr.Call
                                        {
                                            DynamicRemote: false, IsCoreMapDefault: true,
                                            Arguments: [Expr.Variable lookup, Expr.Variable input, var fallback]
                                        }
                                    }, Expr.Variable table]
                                }
                            } changed]
                        } update
                    }]
                || ReadSelectedRecordAlias(alias, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable field } record
                || !DistinctBindings(
                    key,
                    head,
                    record.State,
                    field
                ) || record.Field != changed.Index
                || original.Name != record.State.Name || index.Name != key.Name || item.Name != head.Name
                || table.Name != field.Name || input.Name != field.Name || lookup.Name != key.Name
                || !TryFoldSourceConstant(fallback, out var missing))
            {
                return false;
            }

            // A checked record does not establish the type of its field.
            // A missing key selects the default, a non-map raises badmap.
            if (!HasProvenRecordInput(
                function,
                2,
                update.Name,
                update.Arity
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    Term.A(update.Name),
                    update.Arity
                );
            }

            int invalid = Label();
            owner.EmitTuplePart(2, record.Field, 3);
            EmitProjectionTest(IsMap, 3, invalid);
            EmitKnownMapDefault(
                XRegisterTag,
                3,
                4,
                () => owner.Operand(XRegisterTag, 0),
                missing
            );
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 4, 1);
            EmitMapInstruction(
                false,
                0,
                3,
                4,
                1
            );
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);

            // The exact key is either new or holds a cons with its former
            // value as tail. The map has changed even for improper tails.
            EmitOwnedRecordHeap(update.Arity + 1, 3);
            EmitSingleRecordWrite(
                update.Arity,
                record.Field,
                XRegisterTag,
                2,
                XRegisterTag,
                0,
                RecordCopyHint,
                () => owner.EmitTypedRegister(0, MapTypeBits)
            );
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitDefaultMapError(XRegisterTag, 3, null);

            return true;
        }

        private bool TryEmitMappedConsUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable head, Erlang.Pattern.Variable table],
                        Body: Expr.Map
                        {
                            Base: Expr.Variable basis, Fields: [
                                {
                                    Exact: var exact, Key: Expr.Variable field,
                                    Value: Expr.List { Items: [Expr.Variable item], Tail: Expr.Call { DynamicRemote: false } lookup }
                                }]
                        }
                    }]
                || !DistinctBindings(key, head, table) || basis.Name != table.Name || field.Name != key.Name
                || item.Name != head.Name || !ReadsMapGet(lookup) || !MatchesVariables(lookup.Arguments, key, table)
                || !HasStructuralMapArgument(function, 2))
            {
                return false;
            }

            // A successful lookup proves the exact key is present, even
            // when the value is not a list. Build an ordinary cons cell.
            owner.EmitCallLine(lookup, location);
            EmitStructuralMapRead(0, 2, 3);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 1);
            EmitMapInstruction(
                exact,
                0,
                2,
                3,
                1
            );
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitCapturedKeyMapper(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || owner.receiveScratchRegisters is not null
                || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator] }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable table],
                    Body: Expr.List
                    {
                        Items: [Expr.Call { Arguments: [Expr.Call { DynamicRemote: false } lookup] } invoke],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } loop
                    }
                }, ..]
                || !DistinctBindings(key, tail, table) || loop.Function != function.Name
                || !MatchesVariables(loop.Arguments, tail, table) || !ReadsMapGet(lookup)
                || !MatchesVariables(lookup.Arguments, key, table) || !BindActionCall(ref invoke)
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || !HasStructuralMapArgument(function, 1))
            {
                return false;
            }

            // Keep the projection before the first frame. Neither the
            // lookup nor list destructuring needs a saved register.
            int empty = Label();
            EmitProjectList(
                0,
                2,
                0,
                empty
            );
            owner.EmitCallLine(lookup, location);
            EmitStructuralMapRead(2, 1, 2);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(invoke, CallLocation(lookup, location));
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitRecursiveCons(entry, 2);
            if (function.Clauses[^1].Body is Expr.Call failure && CallLocation(failure, location) == location)
            {
                owner.EmitMappingEnd(empty, Label());
            }
            else
            {
                EmitRecursiveListMappingEnd(function, empty);
            }

            return true;
        }
    }
}
