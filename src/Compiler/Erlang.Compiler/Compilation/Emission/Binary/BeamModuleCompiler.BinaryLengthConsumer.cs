using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasBinaryProducer(FunctionDefinition function) =>
            CanEmitClosedTryTuple(function) && AllPrivateSources(function, 0, call =>
                call is { Function: AutoImportNames.ListToBinary, Arguments.Count: 1 } && owner.ResolvesErlangBif(call));

        private bool TryEmitOffsetSeed(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable input, ..] args,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Call size, Right: Expr.Literal { Value: Integer step } }, ..]
                    } next
                }]
                || !IndependentVariables(args) || args.Any(IsWildcard) || function.Arity >= FirstReservedXRegister - 1
                || !MatchesVariables(next.Arguments.Skip(1).ToArray(), args.Cast<Erlang.Pattern.Variable>().ToArray())
                || !IsDirectStateBif(guard, AutoImportNames.IsBinary, input.Name)
                || !IsDirectStateBif(size, AutoImportNames.ByteSize, input.Name)
                || !entries.ContainsKey((next.Function, next.Arguments.Count)) || !HasBinaryProducer(function))
                return false;

            int extra = function.Arity;
            EmitStateByteSize(
                size,
                0,
                extra,
                extra
            );
            EmitCheckedArithmetic(ErlangOperators.Minus, extra + 1);
            owner.EmitTypedRegister(
                extra,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, extra);
            for (int i = extra; i > 0; i--)
            {
                owner.Op(Swap, XRegisterTag, i - 1);
                owner.Operand(XRegisterTag, i);
            }

            EmitTerminalCallTail(
                next,
                null,
                false,
                0
            );

            return true;
        }

        private bool HasOffsetSeeds(FunctionDefinition function, Expr.Call recursive)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, edge) =>
            {
                if (ReferenceEquals(edge, recursive))
                    return true;

                if (caller.Clauses is not [{ Patterns: [Erlang.Pattern.Variable input, ..], Body: Expr.Call tail }]
                    || !ReferenceEquals(tail, edge)
                    || edge.Arguments is not [Expr.Binary
                    {
                        Operator: ErlangOperators.Minus, Left: Expr.Call size,
                        Right: Expr.Literal { Value: Integer }
                    }, Expr.Variable source, ..]
                    || source.Name != input.Name || !IsDirectStateBif(size, AutoImportNames.ByteSize, input.Name)
                    || !HasBinaryProducer(caller))
                    return false;

                seeded = true;

                return true;
            }
            ) && seeded;
        }

        private bool TryEmitOffsetScan(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 8
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer stop }, ..] entry,
                    Body: Expr.Call { Module: null, DynamicRemote: false } resume
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable offset, Erlang.Pattern.Variable buffer, Erlang.Pattern.Variable apply,
                        Erlang.Pattern.Variable onError, Erlang.Pattern.Variable handle, Erlang.Pattern.Variable name,
                        Erlang.Pattern.Variable rest, Erlang.Pattern.Variable state] args,
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selector, Clauses: [
                        {
                            Guard: { } guard, Patterns: [BitPattern
                            {
                                Segments: [
                                {
                                    Value: Erlang.Pattern.Variable prefix, Specification:
                                    {
                                        Type: BitSegmentTypes.Binary,
                                        Unit: BitSyntaxDefaults.BinaryUnit, Size: Expr.Variable count
                                    }
                                },
                                { Value: Erlang.Pattern.Variable key, Specification: var byteSpec }, var final]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable part, var ignored] },
                                    Value: Expr.Call
                                    {
                                        Function: AutoImportNames.SplitBinary, Arguments: [Expr.Variable source,
                                            Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable used, Right: Expr.Literal { Value: Integer amount } } add]
                                    } split
                                },
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call
                                    {
                                        Arguments: [Expr.List { Items: [Expr.Tuple triple], Tail: Expr.Variable items }, Expr.Variable original]
                                    } update
                                },
                                    Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Call convert, Expr.Variable result] }]
                            }
                        },
                        {
                            Guard: null, Patterns: [var other], Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Variable pos,
                                    Right: Expr.Literal { Value: Integer delta }
                                } subtract, ..]
                            } recur
                        }]
                    }
                }]
                || !IndependentVariables(entry.Skip(1)) || entry.Skip(1).Any(IsWildcard)
                || !entries.ContainsKey((resume.Function, 7)) || !IsByte(byteSpec)
                || ReadBinaryTailBinding(final) is not { } suffix || !IsWildcard(ignored) || !IsWildcard(other)
                || !DistinctBindings(
                    offset,
                    buffer,
                    apply,
                    onError,
                    handle,
                    name,
                    rest,
                    state,
                    key,
                    suffix,
                    part,
                    changed
                )
                || !IndependentVariables(
                    [prefix],
                    offset,
                    buffer,
                    apply,
                    onError,
                    handle,
                    name,
                    rest,
                    state,
                    key,
                    suffix,
                    part,
                    changed
                )
                || count.Name != offset.Name || used.Name != offset.Name || pos.Name != offset.Name || selector.Name != buffer.Name
                || source.Name != buffer.Name || !owner.ResolvesErlangBif(split) || !TryResolveOrdinaryCallTarget(update, out _)
                || !MatchesVariables(
                    triple.Items,
                    suffix,
                    name,
                    handle
                ) || items.Name != rest.Name || original.Name != state.Name
                || callback.Name != apply.Name || result.Name != changed.Name || !IsDirectStateBif(convert, AutoImportNames.BinaryToList, part.Name)
                || recur.Function != function.Name || !entries.ContainsKey((recur.Function, 8))
                || !MatchesVariables(
                    recur.Arguments.Skip(1).ToArray(),
                    buffer,
                    apply,
                    onError,
                    handle,
                    name,
                    rest,
                    state
                )
                || !HasOffsetSeeds(function, recur))
                return false;

            var initial = entry.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!MatchesVariables(
                resume.Arguments,
                initial[1],
                initial[2],
                initial[0],
                initial[3],
                initial[4],
                initial[5],
                initial[6]
            ))
                return false;

            var domain = new SortedSet<byte>();
            IReadOnlyList<Expr> alternatives = guard is Expr.GuardAlternatives choices ? choices.Items : [guard];
            if (alternatives.Any(condition => !ReadByteDomain(condition, key.Name, domain)) || domain.Count < 2)
                return false;

            int inspect = Label();
            int found = Label();
            int retry = Label();
            owner.Op(ExactEqualTest, LabelTag, inspect);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(stop);
            owner.MoveToX0(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            for (int i = 4; i < 8; i++)
                owner.MoveRegister(
                    XRegisterTag,
                    i,
                    XRegisterTag,
                    i - 1
                );

            EmitTerminalCallTail(
                resume,
                null,
                false,
                0
            );
            Mark(inspect);
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 8);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 8);
            owner.Op(SkipBinaryBits, LabelTag, retry);
            owner.EmitMatchContext(8);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            // ensure_at_least, integer and get_tail each include their command atom.
            const int ensureOperands = 3;
            const int integerOperands = 6;
            const int tailOperands = 4;
            EmitBitMatchHeader(
                8,
                retry,
                ensureOperands + integerOperands + tailOperands,
                ByteMatrixWidth,
                BitSyntaxDefaults.NumericUnit
            );
            EmitBitSegment(
                byteSpec,
                ByteMatrixWidth,
                9,
                XRegisterTag,
                9
            );
            EmitByteTailOperands(10, 8, BitSyntaxDefaults.NumericUnit);
            EmitScanByteSelect(9, retry, domain.Select(v => (v, found)).ToArray());
            Mark(found);
            var at = location;
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 9);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(amount);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(9, 6);
            for (int i = 8; i >= 4; i--)
                SaveOutgoingX(i, 8 - i);

            SaveOutgoingX(2, 5);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(split, at);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(YRegisterTag, 4);
            EmitFormatCons(
                XRegisterTag,
                1,
                YRegisterTag,
                2,
                1
            );
            SaveOutgoingX(0, 4);
            ReloadOutgoingY(1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitRangeTrim(4, 2);
            at = EmitBranchCall(update, at);
            EmitSavedRecordField(0, 0, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitConvertedApplication(convert, at);
            Mark(retry);
            at = location;
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 8);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 0);
            EmitTerminalCallTail(
                recur,
                null,
                false,
                0
            );

            return true;
        }

        private void EmitConvertedApplication(Expr.Call convert, BeamSourceLocation at)
        {
            EmitBranchCall(convert, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            owner.Op(CallFun, BeamWire.UnsignedTag, 2);
            owner.EmitFrameReturn(2);
        }

        private bool TryEmitConvertedChunk(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable apply, Erlang.Pattern.Variable recover, Erlang.Pattern.Variable previous,
                        Erlang.Pattern.Variable handle, Erlang.Pattern.Variable name, Erlang.Pattern.Variable rest, Erlang.Pattern.Variable state] args,
                    Body: Expr.Case
                    {
                        Value: Expr.Call read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable data] }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Call { Function: AutoImportNames.ListToBinary, Arguments: [Expr.List { Tail: null } list] } join, ..]
                            } forward
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom done }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call close },
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call
                                    {
                                        Arguments: [Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable key, Expr.Literal marker] }], Tail: Expr.Variable tail },
                                    Expr.Variable original]
                                    } update
                                },
                            Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Call convert, Expr.Variable result] }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable failure], Body: Expr.Call { Function: AutoImportNames.Exit } exit }]
                    }
                }]
                || !DistinctBindings(
                    apply,
                    recover,
                    previous,
                    handle,
                    name,
                    rest,
                    state
                )
                || new[] { data, changed, failure }.Any(v => IsWildcard(v) || args.Cast<Erlang.Pattern.Variable>().Any(a => a.Name == v.Name))
                || !MatchesVariables(
                    read.Arguments,
                    handle,
                    name,
                    previous
                ) || !MatchesVariables(list.Items, previous, data)
                || !MatchesVariables(
                    forward.Arguments.Skip(1).ToArray(),
                    apply,
                    recover,
                    handle,
                    name,
                    rest,
                    state
                )
                || !MatchesVariables(close.Arguments, handle) || !MatchesVariables(exit.Arguments, failure)
                || key.Name != name.Name || tail.Name != rest.Name || original.Name != state.Name
                || callback.Name != apply.Name || result.Name != changed.Name || !entries.ContainsKey((forward.Function, 7))
                || !IsDirectStateBif(convert, AutoImportNames.BinaryToList, previous.Name)
                || !owner.ResolvesErlangBif(join) || !owner.ResolvesErlangBif(exit)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(close, out _)
                || !TryResolveOrdinaryCallTarget(update, out _))
                return false;

            int other = Label();
            int error = Label();
            int invalid = Label();
            EmitFrameAllocation(7, 7);
            for (int i = 6; i >= 0; i--)
                SaveOutgoingX(i, 6 - i);

            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(read, location);
            owner.Op(IsTuple, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                error,
                TupleTypeBits
            );
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitFormatCons(
                YRegisterTag,
                4,
                XRegisterTag,
                0,
                0
            );
            EmitFrameInitialization(4, 5);
            EmitBranchCall(join, at);
            for (int i = 0; i < 4; i++)
                ReloadOutgoingY(i, 6 - i);

            ReloadOutgoingY(5, 2);
            ReloadOutgoingY(6, 1);
            EmitTerminalCallTail(
                forward,
                null,
                true,
                7
            );
            Mark(other);
            owner.EmitAtomTest(0, done.Name, error);
            ReloadOutgoingY(3, 0);
            owner.EmitSlotKills([3, 5]);
            var failedAt = EmitBranchCall(close, at);
            EmitExactInput(0, expected.Value, invalid);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(marker.Value);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                1,
                0
            );
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(4, 3);
            var updated = EmitBranchCall(update, failedAt);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            EmitConvertedApplication(convert, updated);
            Mark(error);
            owner.EmitCallLine(exit, at);
            EmitTerminalCallTail(
                exit,
                ErlangModuleNames.Module,
                true,
                7
            );
            EmitRegisterTupleMatchFailures([(invalid, failedAt)]);

            return true;
        }

        private sealed record RangeCollection(
            Expr.Call Split,
            Expr.Call Convert,
            Expr.Call Recur,
            Expr.Binary Advance
        );

        private RangeCollection? ReadRangeCollection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [BitPattern { Segments: [] }, ..], Body: var empty } initial,
                {
                    Patterns: [Pattern.Variable data, Pattern.Variable state, Pattern.Variable current, Pattern.Variable end],
                    Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable lower, Right: Expr.Variable upper },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable chunk, Pattern.Variable tail] },
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable source, Expr.Bits { Segments: [] }] } split
                        },
                        Expr.List
                        {
                            Items: [Expr.Tuple
                            {
                                Items: [Expr.Variable index,
                            Expr.Call { Arguments: [Expr.Variable value, Expr.Variable context] } convert]
                            }],
                            Tail: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable next, Expr.Variable other, Expr.Binary step, Expr.Variable limit]
                            } recur
                        }]
                    }
                },
                { Guard: null, Body: var done } fallback]
                || !HasUnconditionalParameters(fallback) || !HasUnconditionalParameters(initial with { Patterns = initial.Patterns.Skip(1).ToArray() })
                || !TryFoldSourceConstant(empty, out var a) || a is not Nil || !TryFoldSourceConstant(done, out var b) || b is not Nil
                || !DistinctBindings(
                    data,
                    state,
                    current,
                    end,
                    chunk,
                    tail
                )
                || lower.Name != current.Name || upper.Name != end.Name || data.Name != source.Name
                || current.Name != index.Name || value.Name != chunk.Name || context.Name != state.Name || tail.Name != next.Name
                || other.Name != state.Name || limit.Name != end.Name || !IsPositiveIncrement(step, current.Name)
                || recur.Function != function.Name || !TryResolveOrdinaryCallTarget(convert, out _)
                || !localFunctions.TryGetValue((split.Function, 2), out var callee) || owner.IsDeclaredNative((split.Function, 2))
                || callee.Clauses.Any(row => row.Body is not Expr.Tuple { Items.Count: 2 }
                    && !(row.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 2 } call && call.Function == split.Function))
                || !HasOnlyLocalCalls(
                    function,
                    4,
                    (_, call) => ReferenceEquals(call, recur)
                    || call.Arguments is [_, _, Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus },
                        Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus }]
                ))
            {
                return null;
            }

            return new(
                split,
                convert,
                recur,
                step
            );
        }

        private static bool IsWritableSeed(FunctionDefinition function, Expr.Call call) =>
            function.Clauses is [{ Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Call invocation }]
            && ReferenceEquals(call, invocation) && call.Arguments is [Expr.Variable argument, Expr.Bits { Segments: [] }]
            && input.Name != VariableScopeNames.Wildcard && argument.Name == input.Name;

        private void EmitWritableSeed(int slot)
        {
            owner.EmitConstant(Term.I(BinaryComprehensionInitialCapacity), 0);
            owner.instructions.WriteByte(InitializeWritableBinary);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(slot, 0);
        }

        private bool TryEmitRangeCollection(FunctionDefinition function)
        {
            if (function.Clauses is [{ Body: Expr.Call { Module: null, DynamicRemote: false } call }]
                && IsWritableSeed(function, call) && localFunctions.TryGetValue((call.Function, 2), out var callee)
                && !owner.exportedFunctions.Contains((callee.Name, 2))
                && callee.Clauses is [_, _, { Body: Expr.Call { Arguments: [_, Expr.Bits { Segments.Count: 2 }] } }, _])
            {
                EmitBranchFrame(1, 0);
                EmitWritableSeed(0);
                EmitTailLocal(owner.LocalCallTarget(call.Function, 2, entries[(call.Function, 2)]), 2, 1);

                return true;
            }

            if (ReadRangeCollection(function) is not { } plan)
            {
                return false;
            }

            int done = Label();
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(new BitString([]));
            owner.Op(IsGreaterOrEqual, LabelTag, done);
            owner.EmitTypedRegister(3, NumberTypeBits);
            owner.EmitTypedRegister(2, NumberTypeBits);
            EmitBranchFrame(4, 0);
            EmitWritableSeed(3);
            EmitFrameInitialization(3, 4);
            var at = EmitBranchCall(plan.Split, location);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            ReloadOutgoingY(2, 1);
            at = EmitBranchCall(plan.Convert, at);
            owner.EmitArithmeticLine(plan.Advance.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Advance.Operator, 1);
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(((Expr.Literal)plan.Advance.Right).Value);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 4);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(0, 3);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            EmitBranchCall(plan.Recur, at);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            Mark(done);
            owner.EmitLiteralReturn(Nil.Value);

            return true;
        }

        private void EmitRangeTrim(int removed, int remaining)
        {
            owner.Op(TrimFrame, BeamWire.UnsignedTag, removed);
            owner.Operand(BeamWire.UnsignedTag, remaining);
        }

        private sealed record BinaryLengthConsumer(
            Expr.Call Decode,
            Expr.Call Forward,
            Atom Marker,
            Atom ResultTag,
            Expr.Match Split,
            int Reader,
            int Target
        );

        private bool TryEmitBinaryLengthConsumer(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null
                || recursiveClosure is not null || ReadBinaryLengthConsumer(function) is not { } plan)
            {
                return false;
            }

            const int size = 1;
            const int context = 2;
            int definite = Label();
            int invalid = Label();
            EmitFrameAllocation(1, 0);
            owner.EmitCallLine(plan.Decode, location);
            owner.EmitFieldCall(1, plan.Reader);
            owner.EmitTupleElement(0, size);
            owner.EmitTupleElement(1, 0);
            owner.Op(ExactEqualTest, LabelTag, definite);
            owner.EmitTypedRegister(size, AtomTypeBits | IntegerTypeBits, lower: 0);
            owner.LiteralOperand(plan.Marker);
            EmitTailLocal(plan.Target, arity: 1, frame: 0);

            Mark(definite);
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, context);
            owner.Op(SkipBinaryBits, LabelTag, invalid);
            owner.EmitMatchContext(context);
            owner.EmitTypedRegister(size, IntegerTypeBits, lower: 0);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            EmitTaggedRegisterResult(plan.ResultTag);
            owner.EmitFrameReturn(0);

            Mark(invalid);
            var previous = CallLocation(plan.Decode, location);
            owner.EmitArithmeticLine(plan.Split.SourceLine, ref previous);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private BinaryLengthConsumer? ReadBinaryLengthConsumer(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable source]
                        } decode,
                        Clauses:
                            [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom marker }, Pattern.Variable forwarded] }],
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable argument]
                                } forward
                            },
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Variable length, Pattern.Variable bytes] }],
                                Body: Expr.Sequence
                                {
                                    Items:
                                        [
                                            Expr.Match
                                        {
                                            Pattern: BitPattern
                                            {
                                                Segments:
                                                    [
                                                    {
                                                        Value: var ignored,
                                                        Specification:
                                                        {
                                                            Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.BinaryUnit,
                                                            Signed: false, Endian: BitByteOrders.Big, Size: Expr.Variable count
                                                        }
                                                    },
                                                    {
                                                        Value: Pattern.Variable remainder,
                                                        Specification:
                                                        {
                                                            Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null
                                                        }
                                                    }
                                                    ]
                                            },
                                            Value: Expr.Variable binary
                                        } split,
                                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable rest] }
                                        ]
                                }
                            }
                            ]
                    }
                }
                ]
                || source.Name != input.Name || argument.Name != forwarded.Name || count.Name != length.Name
                || binary.Name != bytes.Name || rest.Name != remainder.Name || !IsWildcard(ignored)
                || !DistinctBindings(input, forwarded)
                || !DistinctBindings(
                    input,
                    length,
                    bytes,
                    remainder
                )
                || !entries.TryGetValue((forward.Function, 1), out int target)
                || !entries.TryGetValue((decode.Function, 1), out int reader)
                || !localFunctions.TryGetValue((decode.Function, 1), out var decoder)
                || ReadBinaryLengthPrefix(decoder) is not { } plan || !plan.Indefinite.Equals(marker)
                || !HasBinaryLocalArgument(decoder, binaryRecursion: null, trackBinaryPairResults: true))
            {
                return null;
            }

            return new(
                decode,
                forward,
                marker,
                tag,
                split,
                reader,
                target
            );
        }
    }
}
