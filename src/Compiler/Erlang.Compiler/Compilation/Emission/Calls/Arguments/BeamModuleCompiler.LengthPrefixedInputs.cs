using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_bsm combines adjacent cursor matches and drops the outgoing
        // tail extraction only when every consumer accepts the live context.
        // Width checks, cursor lifetimes and suffix checks remain separate.
        private sealed record SizedSlice(
            BitSegment Header,
            int Bits,
            string Length,
            string Value
        );

        private sealed record SliceProduct(SizedSlice[] Fields, Atom Tag, int[] Order);

        private sealed record SliceFold(
            Expr.Call End,
            Expr.Call Recur,
            Expr.Binary Advance,
            Integer Step,
            SliceProduct Product
        );

        private sealed record SliceBranch(
            Integer Key,
            Term? Constant,
            Atom? Tag,
            Expr.Call? Call,
            BitSegment? Header,
            int Width
        )
        {
            internal bool PassContext => Call?.Arguments.Count == 3;
        }

        private sealed record SliceDispatch(BitSegment Selector, int Width, SliceBranch[] Rows);

        private bool TryEmitLengthPrefixedInputs(FunctionDefinition function, int failure)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (function.Arity == 3 && ReadSliceFold(function) is { } fold && HasClosedSliceInputs(function, fold))
            {
                EmitSliceFold(fold, failure);

                return true;
            }

            if (function.Arity == 1 && ReadSliceDispatch(function) is { } dispatch)
            {
                foreach (var row in dispatch.Rows.Where(row => row.PassContext))
                {
                    if (!localFunctions.TryGetValue((row.Call!.Function, 3), out var target)
                        || ReadSliceFold(target) is not { } consumer || !HasClosedSliceInputs(target, consumer))
                    {
                        return false;
                    }
                }

                EmitSliceDispatch(dispatch, failure);

                return true;
            }

            return function.Arity == 1 && TryEmitSplitSliceProduct(function, failure)
                || function.Arity == 2 && TryEmitComparedSlice(function, failure);
        }

        private static SizedSlice? ReadSizedSlice(BitPatternSegment length, BitPatternSegment bytes)
        {
            if (length.Value is not Erlang.Pattern.Variable size || !ReadUnsignedWidth(length.Specification, out var width)
                || bytes is not
                {
                    Value: Erlang.Pattern.Variable data, Specification:
                    {
                        Type: BitSegmentTypes.Binary, Size: Expr.Variable read, Unit: BitSyntaxDefaults.BinaryUnit,
                        Endian: BitByteOrders.Big, Signed: false
                    }
                }
                || size.Name != read.Name || !DistinctBindings(size, data))
            {
                return null;
            }

            return new(
                length.Specification,
                width,
                size.Name,
                data.Name
            );
        }

        private static SliceProduct? ReadSliceProduct(
            IEnumerable<BitPatternSegment> segments,
            Expr constructor,
            params Erlang.Pattern.Variable[] retained
        )
        {
            var fields = segments.ToArray();
            if (fields.Length == 0 || fields.Length % 2 != 0 || !DistinctBindings(retained)
                || fields.Length / 2 + 4 > BeamOperandParameters.MaximumRegister
                || constructor is Expr.RecordConstruction { Wildcard: not null }
                || ReadProviderTuple(constructor) is not { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple
                || tuple.Items.Count != fields.Length / 2 + 1)
            {
                return null;
            }

            var names = retained.Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            var projected = new Dictionary<string, int>(StringComparer.Ordinal);
            var slices = new SizedSlice[fields.Length / 2];
            for (int i = 0; i < slices.Length; i++)
            {
                if (ReadSizedSlice(fields[2 * i], fields[2 * i + 1]) is not { } slice
                    || !names.Add(slice.Length) || !names.Add(slice.Value))
                {
                    return null;
                }

                projected.Add(slice.Value, i);
                slices[i] = slice;
            }

            var order = new int[slices.Length];
            for (int i = 0; i < order.Length; i++)
            {
                if (tuple.Items[i + 1] is not Expr.Variable item || !projected.Remove(item.Name, out order[i]))
                {
                    return null;
                }
            }

            return new(slices, tag, order);
        }

        private SliceFold? ReadSliceFold(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [BitPattern { Segments.Count: 0 }, Erlang.Pattern.Variable result, Erlang.Pattern.Literal { Value: Integer stop }],
                    Body: Expr.Call { Arguments: [Expr.Variable returned] } end
                },
                {
                    Guard: null,
                    Patterns: [BitPattern { Segments: [.., var tail] } input, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable count],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable product, Value: var constructor },
                            Expr.Call
                        {
                            Arguments: [
                                    Expr.Variable next,
                                    Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable list },
                                    Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer step }
                            } advance]
                        } recur]
                    }
                }]
                || !stop.Value.IsZero || !step.Value.IsOne || IsWildcard(result) || returned.Name != result.Name
                || !BindColumnCall(ref end) || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || ReadBinaryTailBinding(tail) is not { } rest || next.Name != rest.Name
                || head.Name != product.Name || list.Name != acc.Name || value.Name != count.Name
                || ReadSliceProduct(
                    input.Segments.SkipLast(1),
                    constructor,
                    rest,
                    acc,
                    count,
                    product
                ) is not { } plan)
            {
                return null;
            }

            return new(
                end,
                recur,
                advance,
                step,
                plan
            );
        }

        private SliceDispatch? ReadSliceDispatch(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses.Count < 2 || function.Clauses[0].Patterns is not [BitPattern { Segments: [var first, ..] }]
                || !ReadUnsignedWidth(first.Specification, out int width))
            {
                return null;
            }

            var keys = new HashSet<Integer>();
            var rows = new List<SliceBranch>();
            string? cursorConsumer = null;
            foreach (var clause in function.Clauses)
            {
                if (clause.Body is Expr.RecordConstruction { Wildcard: not null } || clause.Guard is not null || clause.Patterns is not [
                        BitPattern { Segments: [{ Value: Erlang.Pattern.Literal { Value: Integer key }, Specification: var selector }, ..] } bits]
                    || !ReadUnsignedWidth(selector, out int other) || other != width || !keys.Add(key)
                    || key.Value < 0 || key.Value > UnsignedCeiling(width))
                {
                    return null;
                }

                var tuple = ReadProviderTuple(clause.Body);
                if (bits.Segments.Count == 1 && TryFoldSourceConstant(tuple ?? clause.Body, out var constant))
                {
                    rows.Add(new(
                        key,
                        constant,
                        null,
                        null,
                        null,
                        0
                    ));
                    continue;
                }

                if (bits.Segments is not [_, var header, var field] || !ReadUnsignedWidth(header.Specification, out int size)
                    || tuple is not { Items: [Expr.Literal { Value: Atom tag }, Expr.Call call] }
                    || !HasOrdinaryClosedTryTarget(call))
                {
                    return null;
                }

                if (call.Arguments is [Expr.Variable argument])
                {
                    if (ReadSizedSlice(header, field) is not { } slice || argument.Name != slice.Value)
                    {
                        return null;
                    }
                }
                else if (call.Arguments is [Expr.Variable suffix, var seed, Expr.Variable count]
                    && header.Value is Erlang.Pattern.Variable source && ReadBinaryTailBinding(field) is { } rest
                    && DistinctBindings(source, rest) && suffix.Name == rest.Name && count.Name == source.Name && IsNilExpression(seed)
                    && (cursorConsumer is null || cursorConsumer == call.Function))
                {
                    cursorConsumer = call.Function;
                }
                else
                {
                    return null;
                }

                rows.Add(new(
                    key,
                    null,
                    tag,
                    call,
                    header.Specification,
                    size
                ));
            }

            return rows.Any(row => row.Call is not null)
                ? new(first.Specification, width, rows.OrderBy(row => row.Key.Value).ToArray())
                : null;
        }

        private bool HasClosedSliceInputs(FunctionDefinition function, SliceFold? fold)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, fold?.Recur))
                    {
                        return true;
                    }

                    if (ReadSliceDispatch(caller) is not { } dispatch
                        || !dispatch.Rows.Any(row => ReferenceEquals(row.Call, site) && row.PassContext == (fold is not null)))
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) && seeded;
        }

        private void EmitSliceHeader(
            BitSegment header,
            int width,
            int context,
            int failure,
            int dest,
            int live,
            int unit = BitSyntaxDefaults.BitStringUnit
        )
        {
            EmitBitMatchHeader(
                context,
                failure,
                9,
                width,
                unit
            );
            EmitBitSegment(
                header,
                width,
                live,
                XRegisterTag,
                dest
            );
        }

        private void EmitSizedSlice(
            BitSegment header,
            int width,
            int context,
            int failure,
            int dest
        )
        {
            EmitSliceHeader(
                header,
                width,
                context,
                failure,
                dest,
                dest
            );
            owner.Op(GetBinarySegment, LabelTag, failure);
            owner.EmitMatchContext(context);
            owner.Operand(BeamWire.UnsignedTag, dest + 1);
            owner.EmitTypedRegister(
                dest,
                IntegerTypeBits,
                0,
                UnsignedCeiling(width)
            );
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, dest);
        }

        private void EmitSliceProduct(SliceProduct plan, int start, int dest)
        {
            EmitOwnedRecordHeap(plan.Fields.Length + 2, start + plan.Fields.Length);
            owner.EmitTupleHeader(XRegisterTag, plan.Fields.Length + 1, dest);
            owner.LiteralOperand(plan.Tag);
            foreach (int index in plan.Order)
            {
                owner.Operand(XRegisterTag, start + index);
            }
        }

        private void EmitSliceFold(SliceFold fold, int failure)
        {
            int next = Label();
            int reject = Label();
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.Resume));
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitCursorPosition(0, 3, 3);
            EmitBitMatchHeader(
                0,
                next,
                2,
                0,
                null
            );
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.LiteralOperand(Term.I(0));
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(fold.End, location);

            Mark(next);
            int register = 4;
            foreach (var field in fold.Product.Fields)
            {
                EmitSizedSlice(
                    field.Header,
                    field.Bits,
                    0,
                    reject,
                    register++
                );
            }

            EmitSliceProduct(fold.Product, 4, 3);
            var previous = location;
            owner.EmitArithmeticLine(fold.Advance.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, fold.Advance.Operator, 2));
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.LiteralOperand(fold.Step);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitFormatCons(
                XRegisterTag,
                3,
                XRegisterTag,
                1,
                1
            );
            EmitPreparedTail(fold.Recur, previous);

            Mark(reject);
            EmitCursorRestore(
                0,
                3,
                0,
                3
            );
            JumpTo(failure);
        }

        private void EmitSliceDispatch(SliceDispatch dispatch, int failure)
        {
            var table = dispatch.Rows.Select(row => (Row: row, Entry: Label())).ToArray();
            int reject = Label();
            owner.BeginBerMatch(failure, 1, 1);
            EmitSliceHeader(
                dispatch.Selector,
                dispatch.Width,
                1,
                reject,
                2,
                2
            );
            owner.EmitMembershipSelect(
                2,
                reject,
                table.Select(item => ((Term)item.Row.Key, item.Entry)),
                IntegerTypeBits,
                (0, UnsignedCeiling(dispatch.Width))
            );

            foreach (var (row, entry) in table.Reverse())
            {
                Mark(entry);
                if (row.Constant is { } constant)
                {
                    EmitExactBinaryTail(reject);
                    owner.EmitConstant(constant, 0);
                    owner.instructions.WriteByte(Return);
                    continue;
                }

                if (row.PassContext)
                {
                    EmitSliceHeader(
                        row.Header!,
                        row.Width,
                        1,
                        reject,
                        0,
                        2,
                        BitSyntaxDefaults.BinaryUnit
                    );
                    EmitFrameAllocation(2, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(Nil.Value, 1);
                }
                else
                {
                    EmitSizedSlice(
                        row.Header!,
                        row.Width,
                        1,
                        reject,
                        2
                    );
                    EmitExactBinaryTail(reject);
                    EmitFrameAllocation(3, 0);
                    owner.MoveToX0(XRegisterTag, 2);
                }

                EmitBranchCall(row.Call!, location);
                EmitOwnedRecordHeap(3, 1);
                EmitResultWrapper(row.Tag!, XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }

            owner.RestoreBerInput(
                reject,
                failure,
                1,
                2
            );
        }

        private bool TryEmitSplitSliceProduct(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [BitPattern { Segments: [.., var tail] } head],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: BitPattern suffix, Value: Expr.Variable binary } check,
                            var constructor]
                    }
                }]
                || ReadBinaryTailBinding(tail) is not { } rest || binary.Name != rest.Name
                || head.Segments.Count < 3 || head.Segments.Count % 2 == 0 || suffix.Segments.Count == 0
                || ReadSliceProduct(head.Segments.SkipLast(1).Concat(suffix.Segments), constructor, rest) is not { } plan
                || !HasClosedSliceInputs(function, null))
            {
                return false;
            }

            // Every entry is the result of a /binary extraction, so the first
            // unsized suffix is aligned. Reuse its position slot only after
            // the head can no longer fail. A body match reports the suffix.
            int bad = Label();
            int reject = Label();
            int split = head.Segments.Count / 2;
            EmitBitMatchStart(0, failure, knownBinary: true);
            EmitCursorPosition(0, 1, 1);
            for (int i = 0; i < plan.Fields.Length; i++)
            {
                if (i == split)
                {
                    EmitCursorPosition(0, 1, i + 2);
                }

                var field = plan.Fields[i];
                EmitSizedSlice(
                    field.Header,
                    field.Bits,
                    0,
                    i < split ? reject : bad,
                    i + 2
                );
            }

            EmitBitMatchHeader(
                0,
                bad,
                2,
                0,
                null
            );
            EmitSliceProduct(plan, 2, 0);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            EmitCursorRestore(
                0,
                1,
                0,
                1
            );
            if (check.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(check.PreprocessorFile ?? location.File, check.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);

            Mark(reject);
            EmitCursorRestore(
                0,
                1,
                0,
                1
            );
            JumpTo(failure);

            return true;
        }

        private bool HasConvertedListArgument(FunctionDefinition caller, Expr.Call site)
        {
            bool IsList(Expr e) => e is Expr.Call
            {
                DynamicRemote: false, Function: AutoImportNames.AtomToList or AutoImportNames.BinaryToList,
                Arguments.Count: 1
            } conversion && owner.ResolvesErlangBif(conversion);

            if (HasKnownArgumentBinding(
                caller,
                site,
                1,
                IsList
            ))
            {
                return true;
            }

            if (site.Arguments[1] is not Expr.Variable captured || captured.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            // A function argument can shadow the surrounding binding. Only
            // admit a direct closure argument, with no intervening scope.
            foreach (var row in caller.Clauses)
            {
                if (row.Body is not Expr.Sequence sequence)
                {
                    continue;
                }

                bool known = false;
                foreach (var item in sequence.Items)
                {
                    if (item is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var source }
                        && name.Name == captured.Name && IsList(source))
                    {
                        known = true;
                    }

                    var expression = item is Expr.Match assignment ? assignment.Value : item;
                    if (known && expression is Expr.Call call && call.Arguments.Any(argument =>
                        argument is Expr.Fun { SelfName: null, Clauses: [{ Guard: null, Patterns: var parameters, Body: var body }] }
                        && ReferenceEquals(body, site)
                        && parameters.All(pattern => pattern is Erlang.Pattern.Variable variable && variable.Name != captured.Name)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryEmitComparedSlice(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable right],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Value: Expr.Variable input, Pattern: BitPattern { Segments: [var length, var bytes, var tail] }
                        } check,
                            Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.NumericNotEqual,
                            Left: Expr.Call
                            {
                                Function: AutoImportNames.BinaryToList, DynamicRemote: false, Arguments: [Expr.Variable extracted]
                            } conversion,
                            Right: Expr.Variable other
                        } comparison]
                    }
                }]
                || ReadEventRecord(pattern) is not { Alias: null } record || !record.Fields.TryGetValue(input.Name, out int index)
                || IsWildcard(right) || other.Name != right.Name || ReadSizedSlice(length, bytes) is not { } slice
                || extracted.Name != slice.Value || ReadBinaryTailBinding(tail) is not { } rest
                || !owner.ResolvesErlangBif(conversion)
                || !HasOnlyLocalCalls(function, 2, HasConvertedListArgument))
            {
                return false;
            }

            var scope = record.Fields.Keys.ToHashSet(StringComparer.Ordinal);
            if (!scope.Add(right.Name) || !scope.Add(slice.Length) || !scope.Add(slice.Value)
                || !IsWildcard(rest) && !scope.Add(rest.Name))
            {
                return false;
            }

            int bad = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                record.Tag,
                record.Count
            );
            owner.EmitTuplePart(0, index, 0);
            owner.Op(StartBinaryMatch, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 2);
            EmitSizedSlice(
                slice.Header,
                slice.Bits,
                2,
                bad,
                3
            );
            EmitBitMatchHeader(
                2,
                bad,
                3,
                0,
                BitSyntaxDefaults.BinaryUnit
            );
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(conversion with
            {
                Module = ErlangModuleNames.Module
            }, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, comparison.Operator, 2));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitColumnMatchFailure(
                bad,
                check,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
