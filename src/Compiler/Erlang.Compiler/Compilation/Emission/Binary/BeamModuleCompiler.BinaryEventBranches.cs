using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BinaryEventHeader(
            Integer Prefix,
            int PrefixWidth,
            int SkipWidth,
            BitSegment Length,
            int LengthWidth,
            int Connection
        );

        private sealed record BinaryEvent(
            Atom Event,
            Atom Record,
            int Arity,
            int Selector,
            bool Serial,
            BinaryEventHeader? Header,
            int Endpoint,
            int Handle,
            int Module,
            int Context,
            Expr.Call? Prepare,
            Expr.Call Measure,
            Expr.Binary? Adjustment,
            Expr.Call Count,
            Expr.Call Accumulate,
            Expr.Call Deliver,
            Expr.Call? Deferred,
            long? Threshold,
            Expr.Call Reset,
            Term Options,
            Atom Result
        );

        private BinaryEvent? ReadBinaryEvent(Clause row)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, ..] } eventTuple, AliasPattern alias],
                    Guard: { } condition,
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } fields,
                            Value: Expr.Variable matched
                        }, .., Expr.Call count, Expr.Call accumulate, var action, var reset, var result]
                    } sequence
                }
                || !ReadEventState(alias, out var state, out var checks) || state.Name != matched.Name
                || checks.Count != fields.Items.Count || checks[0] is not Erlang.Pattern.Literal { Value: Atom checkedTag }
                || !checkedTag.Equals(tag) || ReadRetainedEventResult(result, state.Name) is not { } outcome
                || fields.Items.Skip(1).Any(field => field is not Erlang.Pattern.Variable)
                || !TryResolveOrdinaryCallTarget(count, out _) || !TryResolveOrdinaryCallTarget(accumulate, out _)
                || DiscardedCall(reset) is not { } restore)
            {
                return null;
            }

            var tested = Enumerable.Range(1, checks.Count - 1).Where(index => !IsWildcard(checks[index])).ToArray();
            var selectors = tested.Where(index => checks[index] is Erlang.Pattern.Literal).ToArray();
            if (selectors is not [int selector] || checks[selector] is not Erlang.Pattern.Literal
                {
                    Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } flag
                })
            {
                return null;
            }

            var names = fields.Items.Skip(1).Cast<Erlang.Pattern.Variable>().Where(variable => !IsWildcard(variable)).ToList();
            names.Add(state);
            bool serial = flag.Name == ErlangBooleanAtoms.True;
            Expr.Call? create = null;
            Expr.Call? deferred = null;
            Expr.Binary? adjustment = null;
            BinaryEventHeader? header = null;
            Expr.Call measure;
            Expr.Call deliver;
            Erlang.Pattern.Variable payload;
            Erlang.Pattern.Variable key;
            Erlang.Pattern.Variable? size = null;
            int endpoint = -1;
            int handle = -1;
            long? threshold = null;
            if (eventTuple.Items is [_, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable address, Erlang.Pattern.Variable port, Erlang.Pattern.Variable data]
                && sequence.Items is [
                    _, Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable generated, Value: Expr.Call
                    {
                        Arguments: [Expr.Variable seed, Expr.Variable ip, Expr.Variable number]
                    } prepare
                },
                    Expr.Match { Pattern: Erlang.Pattern.Variable length, Value: Expr.Call bytes }, _, _, _, _, _]
                && tested.Length == 1 && ip.Name == address.Name && number.Name == port.Name
                && TryResolveOrdinaryCallTarget(prepare, out _) && restore.Arguments is [Expr.Variable socket, _])
            {
                names.AddRange([ignored, address, port, data, generated, length]);
                endpoint = Field(socket);
                handle = Field(seed);
                if (endpoint < 1 || handle < 1 || !MatchesVariables(accumulate.Arguments, generated, length))
                {
                    return null;
                }

                create = prepare;
                measure = bytes;
                payload = data;
                key = generated;
                if (serial && action is Expr.Call direct)
                {
                    deliver = direct;
                }
                else if (!serial && action is Expr.Case
                {
                    Value: Expr.Variable value,
                    Clauses: [
                    { Patterns: [Erlang.Pattern.Variable small], Guard: var guard, Body: Expr.Call immediate },
                    { Patterns: [Erlang.Pattern.Variable large], Guard: null, Body: Expr.Call delayed }]
                }
                    && value.Name == length.Name && !names.Contains(small) && !names.Contains(large)
                    && ReadSizeThreshold(guard, small) is long limit)
                {
                    names.Add(large);
                    threshold = limit;
                    deliver = immediate;
                    deferred = delayed;
                    size = large;
                }
                else
                {
                    return null;
                }
            }
            else if (eventTuple.Items is [_, Erlang.Pattern.Variable connection, BitPattern
            {
                Segments: [
                { Value: Erlang.Pattern.Literal { Value: Integer prefix } } first,
                { Value: Erlang.Pattern.Variable unused } second,
                { Value: Erlang.Pattern.Variable lengthName } third,
                { Value: Erlang.Pattern.Variable tail } suffix]
            }]
                && sequence.Items.Count == 6 && tested.Length == 2
                && checks[tested.Single(index => index != selector)] is Erlang.Pattern.Variable compared
                && compared.Name == connection.Name
                && FixedSize(first.Specification) is int prefixWidth and > 0 and <= MaximumEqualityCommandBits
                && FixedSize(second.Specification) is int skip and > 0 and <= MaximumEqualityCommandBits
                && FixedSize(third.Specification) is int width and > 0 and <= MaximumEqualityCommandBits
                && IsFixedBits(first, prefixWidth) && IsFixedBits(second, skip) && IsFixedBits(third, width)
                && IsBinaryTail(suffix, tail.Name) && prefix.Value >= 0 && prefix.Value < (1L << prefixWidth)
                && action is Expr.Call dispatched && accumulate.Arguments is [Expr.Variable counted, Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Literal { Value: Integer }, Right: Expr.Call measured
                } plus]
                && counted.Name == connection.Name && restore.Arguments is [Expr.Variable retained, _]
                && retained.Name == connection.Name)
            {
                names.AddRange([connection, unused, lengthName, tail]);
                header = new(
                    prefix,
                    prefixWidth,
                    skip,
                    third.Specification,
                    width,
                    tested.Single(index => index != selector)
                );
                payload = tail;
                key = connection;
                adjustment = plus;
                measure = measured;
                deliver = dispatched;
                if (!serial)
                {
                    if (condition is Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var left, Right: var right }
                        && ReadSizeThreshold(right, lengthName) is long limit && limit < (1L << width))
                    {
                        threshold = limit;
                        condition = left;
                    }
                    else
                    {
                        size = lengthName;
                        deferred = dispatched;
                    }
                }
            }
            else
            {
                return null;
            }

            if (!DistinctBindings(names.ToArray()) || condition is not Expr.Call { Function: AutoImportNames.IsBinary } binary
                || !owner.ResolvesErlangBif(binary) || !MatchesVariables(binary.Arguments, payload)
                || measure.Function != AutoImportNames.ByteSize || !owner.ResolvesErlangBif(measure)
                || !MatchesVariables(measure.Arguments, payload) || !MatchesVariables(count.Arguments, key)
                || !TryResolveOrdinaryCallTarget(restore, out _) || !TryFoldSourceConstant(restore.Arguments[1], out var options))
            {
                return null;
            }

            int module;
            int context;
            if (serial && deliver.Arguments is [Expr.Variable m, Expr.Variable rh, Expr.Variable h, Expr.Variable msg]
                && h.Name == key.Name && msg.Name == payload.Name && TryResolveOrdinaryCallTarget(deliver, out _))
            {
                module = Field(m);
                context = Field(rh);
            }
            else if (!serial && threshold.HasValue
                && deliver.Arguments is [Expr.Variable target, Expr.Literal { Value: Atom }, Expr.List
                {
                    Tail: null, Items: [Expr.Variable receiver, Expr.Call self, Expr.Variable send, Expr.Variable body]
                }]
                && IsExpandedApply(deliver) && IsReceiverSelf(self) && send.Name == key.Name && body.Name == payload.Name)
            {
                module = Field(target);
                context = Field(receiver);
            }
            else if (!serial && !threshold.HasValue && deferred is not null && ReferenceEquals(deliver, deferred)
                && deliver.Arguments is [Expr.Variable mod, Expr.Variable recipient, _, _, _])
            {
                module = Field(mod);
                context = Field(recipient);
            }
            else
            {
                return null;
            }

            if (module < 1 || context < 1 || deferred is not null
                && (!TryResolveOrdinaryCallTarget(deferred, out _) || size is null
                    || deferred.Arguments is not [Expr.Variable destination, Expr.Variable recipientName, Expr.Variable channel,
                        Expr.Variable total, Expr.Variable message]
                    || Field(destination) != module || Field(recipientName) != context
                    || channel.Name != key.Name || total.Name != size.Name || message.Name != payload.Name))
            {
                return null;
            }

            return new(
                kind,
                tag,
                checks.Count,
                selector,
                serial,
                header,
                endpoint,
                handle,
                module,
                context,
                create,
                measure,
                adjustment,
                count,
                accumulate,
                deliver,
                deferred,
                threshold,
                restore,
                options,
                outcome
            );

            int Field(Expr.Variable variable) => fields.Items.ToList().FindIndex(
                item => item is Erlang.Pattern.Variable field && !IsWildcard(field) && field.Name == variable.Name);

            static long? ReadSizeThreshold(Expr? guard, Erlang.Pattern.Variable input) =>
                guard is Expr.Binary
                {
                    Operator: ErlangOperators.Less, Left: Expr.Variable size, Right: Expr.Literal { Value: Integer bound }
                } && size.Name == input.Name && !IsWildcard(input) && bound.Value > 0 && bound.Value <= OtpSizeUpperBound
                    ? (long)bound.Value : null;
        }

        private static bool SameBinaryEventTests(BinaryEvent first, BinaryEvent next) =>
            first.Event.Equals(next.Event) && first.Record.Equals(next.Record) && first.Arity == next.Arity
            && first.Selector == next.Selector && (first.Header is null && next.Header is null
                || first.Header is { } a && next.Header is { } b && a.Prefix.Equals(b.Prefix)
                && a.PrefixWidth == b.PrefixWidth && a.SkipWidth == b.SkipWidth
                && a.LengthWidth == b.LengthWidth && a.Connection == b.Connection);

        private bool TryEmitMeasuredCallbacks(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity == 5 && TryEmitBoundedSpawnOptions(function)
                || function.Arity == 2 && TryEmitBinaryEventSelection(function);
        }

        private bool TryEmitBoundedSpawnOptions(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable module, Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable key,
                        Erlang.Pattern.Variable length, Erlang.Pattern.Variable message],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.List
                            {
                                Tail: null, Items: [Expr.Literal option, Expr.Tuple
                                {
                                    Items: [Expr.Literal tag, Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Literal { Value: Integer baseSize },
                                        Right: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Multiply, Left: Expr.Literal { Value: Integer scale },
                                            Right: Expr.Variable input
                                        } multiply
                                    } addition]
                                } pair]
                            } options
                        }, var effect, ..]
                    } body
                }]
                || !DistinctBindings(
                    module,
                    receiver,
                    key,
                    length,
                    message,
                    bound
                )
                || input.Name != length.Name || scale.Value <= 0
                || body.Items is not ([_, Expr.Call] or [_, _, Expr.Literal])
                || DiscardedCall(effect) is not
                {
                    Function: AutoImportNames.SpawnOpt,
                    Arguments: [Expr.Literal target, Expr.Literal method, Expr.List
                    {
                        Tail: null, Items: [Expr.Variable a, Expr.Variable b, Expr.Call self, Expr.Variable c, Expr.Variable d]
                    } args, Expr.Variable last]
                } spawn
                || !owner.ResolvesErlangBif(spawn) || !IsReceiverSelf(self)
                || a.Name != module.Name || b.Name != receiver.Name || c.Name != key.Name
                || d.Name != message.Name || last.Name != bound.Name)
            {
                return false;
            }

            long lower = long.MaxValue;
            long upper = 0;
            if (!HasOnlyLocalCalls(function, function.Arity, ProveRange) || scale.Value * upper > long.MaxValue)
            {
                return false;
            }

            var at = location;
            owner.EmitArithmeticLine(multiply.SourceLine, ref at);
            EmitCheckedArithmetic(multiply.Operator, function.Arity);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                lower,
                upper
            );
            owner.LiteralOperand(scale);
            owner.Operand(XRegisterTag, 3);
            owner.EmitArithmeticLine(addition.SourceLine, ref at);
            EmitCheckedArithmetic(addition.Operator, function.Arity);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                (long)scale.Value * lower,
                (long)scale.Value * upper
            );
            owner.LiteralOperand(baseSize);
            owner.Operand(XRegisterTag, 3);

            int words = pair.Items.Count + 1 + (options.Items.Count + args.Items.Count) * ConsHeapWords;
            bool tail = body.Items.Count == 2;
            if (tail)
            {
                EmitOwnedRecordHeap(words, function.Arity);
            }
            else
            {
                EmitFrameAllocation(function.Arity, 0, words);
            }

            owner.EmitTupleHeader(XRegisterTag, pair.Items.Count, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 3);
            EmitBranchCons(() => owner.LiteralOperand(option.Value), 3, 3);
            EmitReceiverSelf(function.Arity);
            int? suffix = null;
            int[] operands = [0, 1, function.Arity, 2, 4];
            for (int index = operands.Length - 1; index >= 0; index--)
            {
                int register = operands[index];
                int destination = index == 0 ? 2 : Math.Min(register, suffix ?? register);
                EmitBranchCons(() => owner.Operand(XRegisterTag, register), suffix, destination);
                suffix = destination;
            }

            owner.EmitOrderedTailMoves([], [(0, target.Value), (1, method.Value)]);
            if (tail)
            {
                EmitPreparedTail(spawn, at);
            }
            else
            {
                EmitBranchCall(spawn, at);
                owner.EmitConstant(((Expr.Literal)body.Items[^1]).Value, 0);
                owner.EmitFrameReturn(0);
            }

            return true;

            bool ProveRange(FunctionDefinition caller, Expr.Call site)
            {
                for (int index = 0; index < caller.Clauses.Count; index++)
                {
                    if (ReadBinaryEvent(caller.Clauses[index]) is not { Serial: false } branch
                        || !ReferenceEquals(branch.Deferred, site))
                    {
                        continue;
                    }

                    if (branch.Header is null && branch.Threshold is long minimum)
                    {
                        lower = Math.Min(lower, minimum);
                        upper = Math.Max(upper, OtpSizeUpperBound);

                        return true;
                    }

                    if (branch.Header is { } bits && index > 0
                        && ReadBinaryEvent(caller.Clauses[index - 1]) is { Serial: false, Threshold: long limit } earlier
                        && SameBinaryEventTests(earlier, branch))
                    {
                        lower = Math.Min(lower, limit);
                        upper = Math.Max(upper, (1L << bits.LengthWidth) - 1);

                        return true;
                    }
                }

                return false;
            }
        }

        private bool TryEmitBinaryEventSelection(FunctionDefinition function)
        {
            if (function.Clauses is not [..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [var message, Expr.List { Tail: null, Items: [Expr.Variable arg] }]
                        } warn, var result]
                    }
                }]
                || !DistinctBindings(input, state) || arg.Name != input.Name
                || !TryResolveOrdinaryCallTarget(warn, out _) || !TryFoldSourceConstant(message, out var format)
                || ReadRetainedEventResult(result, state.Name) is not { } outcome)
            {
                return false;
            }

            int fallback;
            if (function.Clauses is [var first, var second, _]
                && ReadBinaryEvent(first) is { Serial: false, Header: null } choice
                && ReadBinaryEvent(second) is { Serial: true } direct && SameBinaryEventTests(choice, direct))
            {
                int synchronously = Label();
                int bySize = Label();
                int delayed = Label();
                int join = Label();
                fallback = Label();
                EmitDetailRecordTest(
                    0,
                    ((Erlang.Pattern.Tuple)first.Patterns[0]).Items.Count,
                    choice.Event,
                    fallback
                );
                EmitDetailRecordTest(
                    1,
                    choice.Arity,
                    choice.Record,
                    fallback
                );
                owner.EmitTuplePart(1, choice.Selector, 2);
                for (int index = 2; index < ((Erlang.Pattern.Tuple)first.Patterns[0]).Items.Count; index++)
                {
                    owner.EmitTuplePart(0, index, index + 1);
                }

                owner.EmitAtomSelection(
                    2,
                    fallback,
                    ErlangBooleanAtoms.False,
                    bySize,
                    ErlangBooleanAtoms.True,
                    synchronously
                );
                Mark(synchronously);
                EmitPreparedBinaryEvent(
                    direct,
                    fallback,
                    delayed,
                    join
                );
                Mark(bySize);
                EmitPreparedBinaryEvent(
                    choice,
                    fallback,
                    delayed,
                    join
                );
            }
            else if (function.Clauses is [var left, var right, var shortRow, var longRow, var ordinaryRow, var invalidRow, _]
                && ReadBinaryEvent(shortRow) is { Serial: false, Header: { } bits, Threshold: long threshold } small
                && ReadBinaryEvent(longRow) is { Serial: false, Threshold: null } large
                && ReadBinaryEvent(ordinaryRow) is { Serial: true } regular
                && SameBinaryEventTests(small, large) && SameBinaryEventTests(small, regular)
                && Stop(left) is { } a && Stop(right) is { } b
                && !a.Tag.Equals(b.Tag) && a.Reason.Equals(b.Reason) && a.Action.Equals(b.Action)
                && invalidRow is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable socket, Erlang.Pattern.Variable packet]
                    }, Erlang.Pattern.Variable original],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call bad, Expr.Call
                        {
                            Arguments: [var description, Expr.List { Tail: null, Items: [Expr.Variable value] }]
                        } report, var unchanged]
                    }
                }
                && DistinctBindings(socket, packet, original) && kind.Equals(small.Event) && packet.Name == value.Name
                && MatchesVariables(bad.Arguments, socket) && TryResolveOrdinaryCallTarget(bad, out _)
                && TryResolveOrdinaryCallTarget(report, out _) && TryFoldSourceConstant(description, out var detail)
                && ReadRetainedEventResult(unchanged, original.Name) is { } retained)
            {
                int triple = Label();
                int serial = Label();
                int test = Label();
                int defer = Label();
                int invalid = Label();
                int pair = Label();
                int done = Label();
                fallback = Label();
                owner.EmitTupleArityDispatch(fallback, [(2, pair), (3, triple)]);
                Mark(triple);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, small.Event.Name, fallback);
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitTuplePart(0, 2, 0);
                owner.Op(StartBinaryMatch, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.Operand(XRegisterTag, 3);
                const int ensureOperands = 3;
                const int equalityOperands = 4;
                const int skipOperands = 2;
                const int integerOperands = 6;
                EmitBitMatchHeader(
                    3,
                    invalid,
                    ensureOperands + equalityOperands + skipOperands + integerOperands,
                    bits.PrefixWidth + bits.SkipWidth + bits.LengthWidth,
                    BitSyntaxDefaults.BinaryUnit
                );
                EmitFixedBitEquality(bits.PrefixWidth, bits.Prefix.Value);
                owner.Operand(AtomTag, owner.Intern(SkipBits));
                owner.Operand(BeamWire.UnsignedTag, bits.SkipWidth);
                EmitBitSegment(
                    bits.Length,
                    bits.LengthWidth,
                    4,
                    XRegisterTag,
                    4
                );
                EmitDetailRecordTest(
                    1,
                    small.Arity,
                    small.Record,
                    invalid
                );
                owner.EmitTuplePart(1, bits.Connection, 5);
                owner.EmitTuplePart(1, small.Selector, 6);
                owner.EmitAtomSelection(
                    6,
                    invalid,
                    ErlangBooleanAtoms.False,
                    test,
                    ErlangBooleanAtoms.True,
                    serial
                );
                Mark(serial);
                CompareConnection(invalid);
                EmitFramedBinaryEvent(regular);
                Mark(test);
                CompareConnection(invalid);
                EmitEventPayload(XRegisterTag, 0, 5);
                EmitEventThreshold(
                    4,
                    XRegisterTag,
                    (1L << bits.LengthWidth) - 1,
                    threshold,
                    defer
                );
                EmitFramedBinaryEvent(small);
                Mark(defer);
                EmitFramedBinaryEvent(large);

                Mark(invalid);
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(1, 1);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(bad, location);
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
                EmitRangeTrim(1, 1);
                owner.EmitConstant(detail, 0);
                EmitBranchCall(report, at);
                EmitBinaryEventReturn(retained, 0);
                Mark(pair);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomSelection(
                    2,
                    fallback,
                    a.Tag.Name,
                    done,
                    b.Tag.Name,
                    done
                );
                Mark(done);
                EmitOwnedRecordHeap(4, 2);
                owner.EmitTupleHeader(XRegisterTag, 3, 0);
                owner.LiteralOperand(a.Action);
                owner.LiteralOperand(a.Reason);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                return false;
            }

            Mark(fallback);
            EmitFrameAllocation(2, 1, ConsHeapWords);
            SaveOutgoingX(1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(format, 0);
            EmitBranchCall(warn, location);
            EmitBinaryEventReturn(outcome, 0);

            return true;

            void CompareConnection(int failure)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 5);
                owner.Operand(XRegisterTag, 2);
            }

            static (Atom Tag, Term Action, Term Reason)? Stop(Clause row) =>
                row is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable ignored]
                    }, Erlang.Pattern.Variable kept],
                    Body: Expr.Tuple { Items: [Expr.Literal action, Expr.Literal reason, Expr.Variable source] }
                } && DistinctBindings(ignored, kept) && source.Name == kept.Name ? (tag, action.Value, reason.Value) : null;
        }

        private void EmitBinaryEventReturn(Atom marker, int state)
        {
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(marker);
            owner.Operand(YRegisterTag, state);
            owner.EmitFrameReturn(state + 1);
        }

        private void EmitEventPayload(int tag, int destination, int live)
        {
            owner.Op(GetBinaryTail, XRegisterTag, 3);
            owner.Operand(tag, destination);
            owner.Operand(BeamWire.UnsignedTag, live);
        }

        private void EmitEventThreshold(
            int register,
            int tag,
            long upper,
            long threshold,
            int failure
        )
        {
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.LiteralOperand(Term.I(threshold - 1));
            owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                0,
                upper,
                registerTag: tag
            );
        }

        private BeamSourceLocation EmitEventMeasure(
            Expr.Call call,
            BeamSourceLocation previous,
            int payload,
            int live,
            int output,
            int destination,
            int? unit = null
        )
        {
            owner.EmitCallLine(call, previous);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 1));
            owner.EmitTypedRegister(
                payload,
                MatchableTypeBits,
                registerTag: YRegisterTag,
                unit: unit
            );
            owner.Operand(output, destination);

            return CallLocation(call, previous);
        }

        private void EmitPreparedBinaryEvent(
            BinaryEvent plan,
            int failure,
            int delayed,
            int join
        )
        {
            owner.Op(IsBinary, LabelTag, failure);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(6, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(5, 2);
            SaveOutgoingX(1, 3);
            owner.EmitTuplePart(1, plan.Handle, 0);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(plan.Prepare!, location);
            at = EmitEventMeasure(
                plan.Measure,
                at,
                2,
                1,
                YRegisterTag,
                1,
                BitSyntaxDefaults.BinaryUnit
            );
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(plan.Count, at);
            ReloadOutgoingY(1, 1);
            if (plan.Serial)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 3);
            }

            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(plan.Accumulate, at);
            int state;
            if (plan.Serial)
            {
                owner.EmitTuplePart(
                    2,
                    plan.Context,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    2,
                    plan.Module,
                    0,
                    YRegisterTag
                );
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 3);
                EmitRangeTrim(2, 1);
                at = EmitBranchCall(plan.Deliver, at);
                state = 0;
            }
            else
            {
                owner.EmitTuplePart(
                    3,
                    plan.Context,
                    0,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    3,
                    plan.Module,
                    1,
                    YRegisterTag
                );
                EmitEventThreshold(
                    1,
                    YRegisterTag,
                    OtpSizeUpperBound,
                    plan.Threshold!.Value,
                    delayed
                );
                EmitReceiverSelf(2);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    4
                );
                ReloadOutgoingY(2, 3);
                owner.EmitConstant(((Expr.Literal)plan.Deliver.Arguments[1]).Value, 5);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 2);
                EmitFrameInitialization(0, 3);
                owner.EmitCallLine(plan.Deliver, at);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 4);
                owner.Op(Jump, LabelTag, join);
                Mark(delayed);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 3);
                ReloadOutgoingY(2, 4);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitFrameInitialization(0, 3);
                at = EmitBranchCall(plan.Deferred!, at);
                Mark(join);
                state = 3;
            }

            owner.EmitTuplePart(
                state,
                plan.Endpoint,
                0,
                YRegisterTag
            );
            owner.EmitConstant(plan.Options, 1);
            EmitBranchCall(plan.Reset, at);
            EmitBinaryEventReturn(plan.Result, state);
        }

        private void EmitFramedBinaryEvent(BinaryEvent plan)
        {
            bool lengthLive = plan.Deferred is not null;
            int context = lengthLive ? 2 : 1;
            int connection = context + 1;
            int state = connection + 1;
            int live = lengthLive ? 5 : 4;
            EmitFrameAllocation(live, state + 1);
            if (plan.Threshold.HasValue)
            {
                SaveOutgoingX(0, 0);
            }
            else
            {
                EmitFrameInitialization(0, 1);
            }

            for (int register = live - 1; register > 0; register--)
            {
                SaveOutgoingX(register, live - register);
            }

            if (!plan.Threshold.HasValue)
            {
                EmitEventPayload(YRegisterTag, 0, 4);
            }

            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(plan.Count, location);
            at = EmitEventMeasure(
                plan.Measure,
                at,
                context,
                0,
                XRegisterTag,
                0
            );
            EmitCheckedArithmetic(plan.Adjustment!.Operator, 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                OtpSizeUpperBound
            );
            owner.LiteralOperand(((Expr.Literal)plan.Adjustment.Left).Value);
            owner.Operand(XRegisterTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                context
            );
            EmitRangeTrim(1, state);
            ReloadOutgoingY(connection - 1, 0);
            at = EmitBranchCall(plan.Accumulate, at);
            if (plan.Threshold.HasValue)
            {
                EmitReceiverSelf(1);
                owner.EmitTuplePart(
                    state - 1,
                    plan.Context,
                    0,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    state - 1,
                    plan.Module,
                    2,
                    YRegisterTag
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    4
                );
                ReloadOutgoingY(context - 1, 3);
                owner.EmitConstant(((Expr.Literal)plan.Deliver.Arguments[1]).Value, 5);
                ReloadOutgoingY(connection - 1, 2);
                EmitRangeTrim(context, 2);
                owner.EmitCallLine(plan.Deliver, at);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 4);
                at = CallLocation(plan.Deliver, at);
            }
            else
            {
                owner.EmitTuplePart(
                    state - 1,
                    plan.Context,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    state - 1,
                    plan.Module,
                    0,
                    YRegisterTag
                );
                ReloadOutgoingY(context - 1, plan.Deliver.Arguments.Count - 1);
                if (lengthLive)
                {
                    ReloadOutgoingY(0, 3);
                }

                ReloadOutgoingY(connection - 1, 2);
                EmitRangeTrim(context, 2);
                at = EmitBranchCall(plan.Deliver, at);
            }

            owner.EmitConstant(plan.Options, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(plan.Reset, at);
            EmitBinaryEventReturn(plan.Result, 0);
        }
    }
}
