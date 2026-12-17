using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SliceInputs(
            Erlang.Pattern.Variable Width,
            Erlang.Pattern.Variable Source,
            Erlang.Pattern.Variable State,
            Erlang.Pattern.Variable Bound,
            Erlang.Pattern.Variable Body,
            Erlang.Pattern.Variable Length,
            Erlang.Pattern.Variable Limit
        )
        {
            internal bool Vacant(params Erlang.Pattern.Variable[] values) =>
                DistinctBindings([Width, Source, State, Bound, Body, Length, Limit, .. values]);
        }

        private sealed record SliceMatch(byte[] Prefix, Erlang.Pattern.Variable? Data, Erlang.Pattern.Variable? Tail);

        // Share only a single, byte-aligned dynamic segment followed by a literal
        // prefix. Nonlinear patterns would introduce tests on the saved values.
        private static SliceMatch? ReadSliceMatch(Clause row, SliceInputs inputs)
        {
            if (row.Patterns is not [BitPattern
                {
                    Segments: [
                    {
                        Value: var part, Specification:
                        {
                            Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit,
                            Size: Expr.Variable width
                        }
                    }, ..]
                } bits]
                || width.Name != inputs.Width.Name || !(part is Erlang.Pattern.Variable || IsEffectWildcard(part)))
            {
                return null;
            }

            var data = IsEffectWildcard(part) ? null : (Erlang.Pattern.Variable)part;
            var rest = bits with { Segments = bits.Segments.Skip(1).ToArray() };
            var tail = rest.Segments.Count > 0 ? ReadBinaryTailBinding(rest.Segments[^1]) : null;
            if (tail is not null)
            {
                rest = rest with { Segments = rest.Segments.SkipLast(1).ToArray() };
            }

            return inputs.Vacant(new[] { data, tail }.OfType<Erlang.Pattern.Variable>().ToArray())
                && ReadBinaryLiteral(rest) is { } prefix ? new(prefix, data, tail) : null;
        }

        private static AlignedScanResume? ReadForwardedResume(Expr expression, params Erlang.Pattern.Variable[] parameters)
        {
            return expression is Expr.Tuple
            {
                Items: [Expr.Literal { Value: Atom module },
                Expr.Literal { Value: Atom handler }, Expr.List { Items: var args, Tail: null }]
            }
                && DistinctBindings(parameters) && MatchesVariables(args, parameters)
                ? new([], module, handler) : null;
        }

        private sealed record SliceGuard(
            Term Skip,
            Expr.Call Size,
            Expr.Call Report,
            Term Reason
        );

        private SliceGuard? ReadSliceGuard(Clause row, SliceInputs inputs)
        {
            if (ReadSliceMatch(row, inputs) is not { Prefix.Length: 0, Data: null, Tail: { } rest }
                || row.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable value, Right: Expr.Literal skip },
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Plus,
                            Left: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Call size, Right: Expr.Variable original },
                            Right: Expr.Call total
                        },
                        Right: Expr.Variable bound
                    }
                }
                || value.Name != inputs.Bound.Name || bound.Name != inputs.Bound.Name
                || original.Name != inputs.Width.Name || !IsDirectStateBif(size, AutoImportNames.ByteSize, rest.Name)
                || !IsDirectStateBif(total, AutoImportNames.ByteSize, inputs.Body.Name)
                || row.Body is not Expr.Call { Arguments: [Expr.Literal reason, Expr.Variable rejected] } report
                || rejected.Name != inputs.Bound.Name || !HasOrdinaryClosedTryTarget(report))
            {
                return null;
            }

            return new(
                skip.Value,
                size,
                report,
                reason.Value
            );
        }

        private void EmitSliceGuard(SliceGuard plan, int fallback)
        {
            owner.Op(ExactNotEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(plan.Skip);
            owner.Op(SetBinaryPosition, XRegisterTag, 7);
            owner.Operand(XRegisterTag, 9);
            owner.EmitCallLine(plan.Size, location);
            EmitSizeInstruction(AutoImportNames.ByteSize, 0, 8);
            owner.EmitMatchContext(7);
            owner.Operand(XRegisterTag, 5);
            EmitCheckedArithmetic(ErlangOperators.Plus, 6, fallback);
            owner.EmitTypedRegister(
                5,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.EmitTypedRegister(0, NumberTypeBits, upper: MaximumBitSize);
            owner.Operand(XRegisterTag, 5);
            EmitSizeInstruction(AutoImportNames.ByteSize, fallback, 6);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 4);
            EmitCheckedArithmetic(ErlangOperators.Plus, 6, fallback);
            owner.EmitTypedRegister(5, NumberTypeBits, upper: 2 * MaximumBitSize);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.Operand(XRegisterTag, 4);
            owner.Op(IsLess, LabelTag, fallback);
            owner.Operand(XRegisterTag, 3);
            owner.EmitTypedRegister(4, NumberTypeBits);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.EmitConstant(plan.Reason, 0);
            EmitRegisterTailTarget(plan.Report, 2);
        }

        private sealed record SliceTransfer(
            byte[] Prefix,
            AlignedAppend Content,
            Expr.Call Next,
            Term First,
            Term Second,
            Expr.Bits? Prepend = null,
            List<BinaryConstructionSegment>? Segments = null,
            EntryCall[]? Convert = null
        );

        private SliceTransfer? ReadSliceTransfer(Clause row, SliceInputs inputs)
        {
            if (row.Guard is not null || row.Body is not Expr.Call call || !HasOrdinaryClosedTryTarget(call)
                || ReadSliceMatch(row, inputs) is not { Data: { } data, Tail: { } tail } match)
            {
                return null;
            }

            if (call.Arguments is [Expr.Variable rest, var a, var b,
                    Expr.Tuple { Items: [Expr.Variable bound, var joined, Expr.Variable length, Expr.Variable limit] }]
                && rest.Name == tail.Name && TryFoldSourceConstant(a, out var first) && TryFoldSourceConstant(b, out var second)
                && bound.Name == inputs.Bound.Name && length.Name == inputs.Length.Name && limit.Name == inputs.Limit.Name
                && ReadAlignedAppend(joined, inputs.Body, data) is { } append)
            {
                return new(
                    match.Prefix,
                    append,
                    call,
                    first,
                    second
                );
            }

            if (call.Arguments is not [Expr.Bits { Segments: [.., var last] } prefix, var x, var y, var payload, var compute,
                    Expr.Variable one, Expr.Variable two]
                || !IsByteString(last) || last.Size is not null || last.Value is not Expr.Variable value || tail.Name != value.Name
                || !TryFoldSourceConstant(x, out var left) || !TryFoldSourceConstant(y, out var right)
                || ReadAlignedAppend(payload, inputs.Body, data) is not { } content
                || ReadProjectionChain(compute, inputs.Length.Name) is not { } convert
                || one.Name != inputs.Limit.Name || two.Name != inputs.Limit.Name
                || prefix.Segments.SkipLast(1).Any(item => !IsByte(item) || item.Value is not Expr.Literal { Value: Integer })
                || ReadBinaryConstruction(prefix) is not [.., { Bytes: null }] segments
                || segments.SkipLast(1).Any(segment => segment.Bytes is null))
            {
                return null;
            }

            return new(
                match.Prefix,
                content,
                call,
                left,
                right,
                prefix,
                segments,
                convert
            );
        }

        private void EmitSliceTransfer(SliceTransfer plan)
        {
            var at = location;
            EmitScanSuffix(
                7,
                0,
                9,
                XRegisterTag
            );
            if (plan.Prepend is null)
            {
                EmitAlignedAppend(
                    plan.Content,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    8,
                    1,
                    9,
                    5,
                    at
                );
                owner.EmitTupleHeader(XRegisterTag, 4, 3);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 5);
                owner.Operand(XRegisterTag, 6);
                owner.EmitConstant(plan.Second, 2);
                owner.EmitConstant(plan.First, 1);
                EmitRegisterTailTarget(plan.Next, 4);

                return;
            }

            owner.EmitArithmeticLine(plan.Prepend.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                9,
                BitSyntaxDefaults.BinaryUnit,
                0,
                plan.Segments!.Count,
                0
            );
            foreach (var segment in plan.Segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }
            }

            at = EmitAlignedAppend(
                plan.Content,
                XRegisterTag,
                4,
                XRegisterTag,
                8,
                1,
                9,
                0,
                at
            );
            EmitFrameAllocation(7, 3);
            SaveOutgoingX(6, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 5);
            at = EmitProjectionChain(plan.Convert!, at);
            ReloadOutgoingY(2, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.EmitConstant(plan.Second, 2);
            ReloadOutgoingY(0, 5);
            owner.EmitConstant(plan.First, 1);
            ReloadOutgoingY(0, 6);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                plan.Next,
                null,
                [],
                []
            ), at, 3);
        }

        private sealed record SliceEnvelope(
            byte[] Prefix,
            ResumePayload Payload,
            Expr.Call? Next = null,
            Atom? Module = null,
            Atom? Handler = null,
            Term? Label = null
        );

        private SliceEnvelope? ReadSliceEnvelope(Clause row, SliceInputs inputs)
        {
            if (row.Guard is not null || ReadSliceMatch(row, inputs) is not { Data: { } data } match)
            {
                return null;
            }

            if (match.Tail is { } tail)
            {
                return row.Body is Expr.Call { Arguments: [Expr.Variable suffix, Expr.Variable a, Expr.Variable b, var nested] } next
                    && tail.Name == suffix.Name && a.Name == inputs.Limit.Name && b.Name == inputs.Limit.Name
                    && HasOrdinaryClosedTryTarget(next)
                    && ReadResumePayload(
                        nested,
                        inputs.Body,
                        inputs.Length,
                        data
                    ) is { } wrapped
                    ? new(match.Prefix, wrapped, next) : null;
            }

            if (row.Body is Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom handler },
                    Expr.List { Items: [var first, var inner], Tail: null }]
                }
                && TryFoldSourceConstant(first, out var label)
                && ReadResumePayload(
                    inner,
                    inputs.Body,
                    inputs.Length,
                    data
                ) is { } payload)
            {
                return new(
                    match.Prefix,
                    payload,
                    null,
                    module,
                    handler,
                    label
                );
            }

            return ReadResumePayload(
                row.Body,
                inputs.Body,
                inputs.Length,
                data,
                inputs.Limit
            ) is { Repeats: > 0 } direct
                ? new(match.Prefix, direct) : null;
        }

        private void EmitSliceEnvelope(SliceEnvelope plan)
        {
            bool transfer = plan.Next is not null;
            bool nested = plan.Module is not null;
            int frame = transfer ? 3 : nested ? 1 : 2;
            if (transfer)
            {
                EmitScanSuffix(
                    7,
                    0,
                    9,
                    XRegisterTag
                );
            }

            var at = EmitAlignedAppend(
                plan.Payload.Payload!,
                XRegisterTag,
                4,
                XRegisterTag,
                8,
                transfer ? 1 : 0,
                9,
                0,
                location
            );
            EmitFrameAllocation(nested ? 6 : 7, frame);
            if (transfer)
            {
                SaveOutgoingX(0, 0);
            }

            if (!nested)
            {
                SaveOutgoingX(6, frame - 2);
            }

            SaveOutgoingX(transfer ? 1 : 0, frame - 1);
            owner.MoveToX0(XRegisterTag, 5);
            at = EmitProjectionChain(plan.Payload.Convert, at);
            EmitResumePayload(
                plan.Payload,
                transfer ? 3 : 0,
                frame - 1,
                0,
                nested ? 4 + 2 * ConsHeapWords : 0
            );
            if (plan.Next is { } next)
            {
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitPreparedFrameTail(new EntryCall(
                    next,
                    null,
                    [],
                    []
                ), at, frame);

                return;
            }

            if (nested)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.LiteralOperand(plan.Label!), 0, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(plan.Module!);
                owner.LiteralOperand(plan.Handler!);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitSizedScannerRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable width, Erlang.Pattern.Variable source, AliasPattern alias],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var test,
                        Right: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable requested, Right: Expr.Call size }
                    },
                    Body: Expr.Case
                    {
                        Value: Expr.Variable input, Clauses: [
                        var nested, var direct, var final, var transfer, var more, var tooLarge,
                        { Guard: null, Patterns: [var any], Body: var interrupted }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable n, Erlang.Pattern.Variable buffer, Erlang.Pattern.Variable context], Body: var wait
                }]
                || !TryReadPatternAlias(alias, out var state, out var shape)
                || shape is not Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Variable bound, Erlang.Pattern.Variable body, Erlang.Pattern.Variable length, Erlang.Pattern.Variable limit]
                }
                || !DistinctBindings(
                    width,
                    source,
                    state,
                    bound,
                    body,
                    length,
                    limit
                )
                || !IsDirectStateBif(test, AutoImportNames.IsBinary, source.Name)
                || requested.Name != width.Name || !IsDirectStateBif(size, AutoImportNames.ByteSize, source.Name)
                || input.Name != source.Name || !IsEffectWildcard(any)
                || ReadForwardedResume(
                    interrupted,
                    width,
                    source,
                    state
                ) is not { } partial
                || ReadForwardedResume(
                    wait,
                    n,
                    buffer,
                    context
                ) is not { } fallback
                || partial.Module.Name != fallback.Module.Name || partial.Handler.Name != fallback.Handler.Name)
            {
                return false;
            }

            // Exact and open rows may share their root only when they agree
            // on every prefix byte. The shorter fallback belongs after both.
            var inputs = new SliceInputs(
                width,
                source,
                state,
                bound,
                body,
                length,
                limit
            );
            if (ReadSliceEnvelope(nested, inputs) is not { Prefix: [var a, var b, var c, var d], Module: not null } closed
                || ReadSliceEnvelope(direct, inputs) is not { Next: not null } open || !open.Prefix.SequenceEqual(closed.Prefix)
                || ReadSliceEnvelope(final, inputs) is not { Prefix: [var e, var f, var g, var h, var i], Next: null } second
                || e != a || f != b || g != c || h == d
                || ReadSliceTransfer(transfer, inputs) is not { Prepend: not null } suffix || !suffix.Prefix.SequenceEqual(second.Prefix)
                || ReadSliceTransfer(more, inputs) is not { Prepend: null } resume || !resume.Prefix.SequenceEqual(closed.Prefix.Take(2))
                || ReadSliceGuard(tooLarge, inputs) is not { } guard || !HasAlignedScannerCallers(function, 1))
            {
                return false;
            }

            int exact = Label();
            int firstRest = Label();
            int testSecond = Label();
            int secondRest = Label();
            int shortPrefix = Label();
            int check = Label();
            int suspend = Label();
            owner.EmitTupleCheck(2, 4, suspend);
            owner.EmitCallLine(size, location);
            EmitSizeInstruction(AutoImportNames.ByteSize, 0, 3);
            owner.EmitTypedRegister(1, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsGreaterOrEqual, LabelTag, suspend);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.Operand(XRegisterTag, 0);
            for (int field = 0; field < 4; field++)
            {
                owner.EmitTuplePart(2, field, field + 3);
            }

            // byte_size bounds only the upper end. The match is still fallible
            // for negative, floating-point, or otherwise invalid segment sizes.
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, 7);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 7);
            owner.Op(GetBinarySegment, LabelTag, suspend);
            owner.EmitMatchContext(7);
            owner.Operand(BeamWire.UnsignedTag, 8);
            owner.EmitTypedRegister(0, NumberTypeBits, upper: MaximumBitSize);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 8);
            SaveScanPosition(7, 9);
            ReadScanOctet(
                7,
                10,
                check,
                10
            );
            EmitScanKey(10, a, check);
            EmitScanByteMatch(7, b, check);
            owner.Op(GetBinaryPosition, XRegisterTag, 7);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 9);
            ReadScanOctet(
                7,
                1,
                shortPrefix,
                9
            );
            EmitScanKey(1, c, shortPrefix);
            ReadScanOctet(
                7,
                1,
                shortPrefix,
                9
            );
            EmitScanByteSelect(
                1,
                shortPrefix,
                (d, exact),
                (h, testSecond)
            );

            Mark(exact);
            EmitBitMatchHeader(
                7,
                firstRest,
                2,
                0,
                null
            );
            EmitSliceEnvelope(closed);
            Mark(firstRest);
            EmitSliceEnvelope(open);
            Mark(testSecond);
            EmitScanByteMatch(7, i, shortPrefix);
            EmitBitMatchHeader(
                7,
                secondRest,
                2,
                0,
                null
            );
            EmitSliceEnvelope(second);
            Mark(secondRest);
            EmitSliceTransfer(suffix);
            Mark(shortPrefix);
            owner.Op(SetBinaryPosition, XRegisterTag, 7);
            owner.Operand(XRegisterTag, 0);
            EmitSliceTransfer(resume);
            Mark(check);
            EmitSliceGuard(guard, suspend);
            Mark(suspend);
            EmitScanResume(fallback, 3, retainInput: true);

            return true;
        }
    }
}
