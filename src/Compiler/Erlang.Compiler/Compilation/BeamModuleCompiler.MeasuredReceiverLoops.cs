using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MeasuredFields(
            Expr.Bits Bits, List<BinaryConstructionSegment> Segments, Dictionary<string, int> Fields
        );

        // Permit only literal sizes, pure projections and byte_size calls.
        // A field is forced at its first measurement; otherwise it remains
        // in the tuple until all potentially failing measurements complete.
        private MeasuredFields? ReadMeasuredFields(
            Expr.Bits bits,
            Dictionary<string, int> slots,
            string current,
            Erlang.Pattern.Variable[] fields
        )
        {
            var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < fields.Length; i++)
            {
                string name = fields[i].Name;
                if (name == current || slots.ContainsKey(name) || IsWildcard(fields[i]) || !offsets.TryAdd(name, i))
                {
                    return null;
                }
            }

            var measured = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in bits.Segments)
            {
                if (item.IsStringLiteral || item.Type is not (BitSegmentTypes.Integer or BitSegmentTypes.Binary)
                    || item.Size is not (null or Expr.Literal { Value: Integer }))
                {
                    return null;
                }

                if (item.Value is Expr.Call { Arguments: [Expr.Variable input] } size
                    && item.Type == BitSegmentTypes.Integer && Known(input.Name)
                    && IsDirectStateBif(size, AutoImportNames.ByteSize, input.Name))
                {
                    measured.Add(input.Name);
                }
                else if (item.Value is not Expr.Variable value || !Known(value.Name)
                    || item.Type == BitSegmentTypes.Binary && (item.Size is not null || !measured.Contains(value.Name)))
                {
                    return null;
                }
            }

            if (measured.Count == 0 || measured.Count + fields.Length + bits.Segments.Count + 1 >= FirstReservedXRegister)
            {
                return null;
            }

            return new(bits, ReadBinaryConstruction(bits), offsets);

            bool Known(string name) => slots.ContainsKey(name) || name == current || offsets.ContainsKey(name);
        }

        private BeamSourceLocation EmitMeasuredFields(
            MeasuredFields plan,
            int tuple,
            Dictionary<string, int> slots,
            string current,
            int output,
            BeamSourceLocation previous
        )
        {
            var locations = slots.ToDictionary(pair => pair.Key, pair => (Tag: YRegisterTag, Slot: pair.Value), StringComparer.Ordinal);
            locations.Add(current, (XRegisterTag, 0));
            var known = new HashSet<string>(StringComparer.Ordinal) { current };
            var sizes = new Dictionary<int, int>();
            int live = 1;
            foreach (var segment in plan.Segments)
            {
                if (segment.Value is not Expr.Call size)
                {
                    continue;
                }

                var name = ((Expr.Variable)size.Arguments[0]).Name;
                Require(name);
                owner.EmitCallLine(size, previous);
                previous = CallLocation(size, previous);
                owner.Op(GcBifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
                Read(name, known.Contains(name));
                sizes.Add(segment.Number, live);
                owner.Operand(XRegisterTag, live++);
                known.Add(name);
            }

            foreach (var value in plan.Segments.Select(s => s.Value).OfType<Expr.Variable>())
            {
                Require(value.Name);
            }

            owner.EmitArithmeticLine(plan.Bits.SourceLine, ref previous);
            owner.BeginBinaryConstruction(
                0,
                live,
                BinaryConstructionResultUnit(plan.Segments),
                output,
                plan.Segments.Count
            );
            foreach (var segment in plan.Segments)
            {
                EmitBinaryConstructionSegment(segment);
                if (segment.Value is Expr.Variable name)
                {
                    Read(name.Name, segment.Kind == BitSegmentTypes.Binary);
                }
                else
                {
                    owner.EmitTypedRegister(
                        sizes[segment.Number],
                        IntegerTypeBits,
                        0,
                        MaximumBitSize
                    );
                }

                owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
            }

            return previous;

            void Require(string name)
            {
                if (!locations.ContainsKey(name))
                {
                    EmitSavedRecordField(tuple, plan.Fields[name], live);
                    locations.Add(name, (XRegisterTag, live++));
                }
            }

            void Read(string name, bool matchable)
            {
                var source = locations[name];
                if (matchable)
                {
                    owner.EmitTypedRegister(
                        source.Slot,
                        MatchableTypeBits,
                        registerTag: source.Tag,
                        unit: name == current ? BitSyntaxDefaults.BinaryUnit : null
                    );
                }
                else
                {
                    owner.Operand(source.Tag, source.Slot);
                }
            }
        }

        private sealed record PendingNotification(
            Expr.Call Effect,
            Expr.Binary Send,
            Term Tag,
            int[] Sources,
            int To,
            bool Success
        );

        private PendingNotification? ReadPendingNotification(
            Expr body,
            Dictionary<string, int> slots,
            Erlang.Pattern.Variable received,
            Erlang.Pattern.Variable result,
            bool success
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Call effect,
                Expr.Binary
                    {
                        Operator: ErlangOperators.Send, Left: Expr.Variable target,
                        Right: Expr.Tuple { Items: [Expr.Literal tag, ..] } message
                    } send]
                }
                || !slots.TryGetValue(target.Name, out int to) || to < 2
                || !TryResolveOrdinaryCallTarget(effect, out var module)
                || effect.Arguments.Count != (success ? 2 : 1)
                || effect.Arguments[0] is not Expr.Variable input || input.Name != received.Name
                || success && (effect.Arguments[1] is not Expr.Variable who || who.Name != target.Name))
            {
                return null;
            }

            var sources = new List<int>();
            foreach (var item in message.Items.Skip(1))
            {
                if (item is not Expr.Variable field)
                {
                    return null;
                }

                if (field.Name == result.Name)
                {
                    sources.Add(0);
                }
                else if (success && field.Name == received.Name)
                {
                    sources.Add(1);
                }
                else if (slots.TryGetValue(field.Name, out int saved) && saved >= 2)
                {
                    sources.Add(saved);
                }
                else
                {
                    return null;
                }
            }

            return new(
                effect with { Module = module },
                send,
                tag.Value,
                sources.ToArray(),
                to,
                success
            );
        }

        private void EmitPendingNotification(PendingNotification plan, BeamSourceLocation at)
        {
            if (plan.Success)
            {
                ReloadOutgoingY(plan.To, 1);
            }

            ReloadOutgoingY(1, 0);
            if (!plan.Success)
            {
                EmitFrameInitialization(1, 2);
            }

            at = EmitBranchCall(plan.Effect, at);
            EmitOwnedRecordHeap(plan.Sources.Length + 2, 0);
            if (plan.Success && plan.Sources.Contains(0))
            {
                EmitSavedRecordField(0, 1, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, plan.Sources.Length + 1, 1);
            owner.LiteralOperand(plan.Tag);
            foreach (int source in plan.Sources)
            {
                owner.Operand(source == 0 && plan.Success ? XRegisterTag : YRegisterTag, source);
            }

            EmitFrameInitialization(0, plan.Success ? 2 : 1);
            ReloadOutgoingY(plan.To, 0);
            owner.EmitArithmeticLine(plan.Send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
        }

        private bool TryEmitMeasuredReceiverLoop(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 1 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call poll,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable received]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    var read,
                                    Expr.Match { Pattern: Erlang.Pattern.Variable current, Value: var normalize },
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable packet, Value: Expr.Case
                                    {
                                        Value: Expr.Variable option, Clauses: [
                                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Bits plain },
                                        { Guard: null, Patterns: [Erlang.Pattern.Tuple config], Body: Expr.Bits packed }]
                                    } selector
                                },
                                    Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Arguments: [
                                            Expr.Variable target, Expr.Variable mode, Expr.Variable data, var timeout]
                                    } request,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                    Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable result]
                                        }], Body: var accept
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var reject }]
                                },
                                    Expr.Call next]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom end }, Erlang.Pattern.Literal reason]
                            }], Body: var done
                        }]
                    } loop
                } row] || !HasUnconditionalParameters(row) || ok.Name == end.Name
                || ReadProjectedPairMatch(read, received) is not { First: Erlang.Pattern.Variable value } pair
                || config.Items.Any(field => field is not Erlang.Pattern.Variable)
                || !TryResolveOrdinaryCallTarget(poll, out var source)
                || !TryResolveOrdinaryCallTarget(request, out var destination)
                || ReadProjectionChain(normalize, value.Name) is not { Length: > 0 } conversion
                || conversion[^1] is not
                {
                    Module: ErlangModuleNames.Module,
                    Call.Function: AutoImportNames.ListToBinary or AutoImportNames.IolistToBinary
                }
                || !TryFoldSourceConstant(timeout, out var constant)
                || !TryFoldSourceConstant(done, out var terminal) || data.Name != packet.Name
                || !HasOrdinaryClosedTryTarget(next) || next.Function != function.Name)
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int width = args.Length;
            int frame = width + 2;
            if (!MatchesVariables(poll.Arguments, args[0]) || !MatchesVariables(next.Arguments, args)
                || !DistinctBindings([.. args, received, value, pair.Second, current, packet, result])
                || !DistinctBindings([.. args, received, value, pair.Second, current, packet, other])
                || !DistinctBindings([.. args, received, value, pair.Second, current, packet, .. config.Items.Cast<Erlang.Pattern.Variable>()]))
            {
                return false;
            }

            var slots = args.Select((input, index) => (input.Name, Slot: frame - index - 1))
                .ToDictionary(item => item.Name, item => item.Slot, StringComparer.Ordinal);
            if (!slots.TryGetValue(option.Name, out int tuple)
                || !slots.TryGetValue(target.Name, out int root) || !slots.TryGetValue(mode.Name, out int kind))
            {
                return false;
            }

            slots.Add(pair.Second.Name, 0);
            slots.Add(received.Name, 1);
            if (ReadMeasuredFields(
                packed,
                slots,
                current.Name,
                config.Items.Cast<Erlang.Pattern.Variable>().ToArray()
            ) is not { } selected
                || ReadMeasuredFields(
                    plain,
                    slots,
                    current.Name,
                    []
                ) is not { } alternate
                || ReadPendingNotification(
                    accept,
                    slots,
                    received,
                    result,
                    true
                ) is not { } passed
                || ReadPendingNotification(
                    reject,
                    slots,
                    received,
                    other,
                    false
                ) is not { } failed)
            {
                return false;
            }

            int readNext = Label();
            int fallback = Label();
            int join = Label();
            int refusal = Label();
            int retry = Label();
            int complete = Label();
            int invalid = Label();
            int unmatched = Label();
            int unknown = Label();
            EmitBranchFrame(width, 2);
            var at = EmitBranchCall(poll with { Module = source }, location);
            owner.EmitTupleCheck(0, 2, unknown);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 1);
            var branches = new[] { (ok, readNext), (end, complete) };
            EmitAtomMatrixSelection(1, unknown, branches.OrderBy(item => item.Item1, AtomDispatchOrder));
            Mark(readNext);
            ReloadOutgoingY(1, 0);
            at = EmitProjectedPairMatch(pair, at, unmatched);
            owner.EmitTuplePart(1, 0, 0);
            EmitRangeProjection(1, 1, 0);
            at = EmitProjectionChain(conversion, at);
            owner.Op(IsTuple, LabelTag, fallback);
            owner.Operand(YRegisterTag, tuple);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(YRegisterTag, tuple);
            owner.Operand(BeamWire.UnsignedTag, config.Items.Count);
            EmitMeasuredFields(
                selected,
                tuple,
                slots,
                current.Name,
                2,
                at
            );
            owner.Op(Jump, LabelTag, join);
            Mark(fallback);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(YRegisterTag, tuple);
            owner.LiteralOperand(missing);
            EmitMeasuredFields(
                alternate,
                tuple,
                slots,
                current.Name,
                2,
                at
            );

            Mark(join);
            ReloadOutgoingY(kind, 1);
            owner.EmitConstant(constant, 3);
            EmitFrameInitialization(0, 1);
            ReloadOutgoingY(root, 0);
            at = EmitBranchCall(request with { Module = destination }, location);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                refusal,
                XRegisterTag,
                0,
                success,
                2
            );
            EmitPendingNotification(passed, at);
            owner.Op(Jump, LabelTag, retry);
            Mark(refusal);
            EmitPendingNotification(failed, at);
            Mark(retry);
            for (int i = width - 1; i >= 0; i--)
            {
                ReloadOutgoingY(frame - 1 - i, i);
            }

            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), at, frame);
            Mark(complete);
            owner.Op(ExactEqualTest, LabelTag, unknown);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(reason.Value);
            owner.EmitConstant(terminal, 0);
            owner.EmitFrameReturn(frame);
            Mark(invalid);
            if (CaseSourceLocation(selector) is { } line)
            {
                owner.EmitLine(line);
            }

            owner.Op(CaseEnd, YRegisterTag, tuple);
            EmitRowFailure(
                unmatched,
                pair.Source,
                XRegisterTag,
                0
            );
            Mark(unknown);
            EmitCaseEnd(CaseSourceLocation(loop));

            return true;
        }
    }
}
