using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDelimiterLoop(FunctionDefinition function, int failure)
        {
            if (function.Arity is not (2 or 3) || function.Clauses.Count != function.Arity + 2
                || function.Clauses.Any(c => c.Guard is not null) || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            bool accumulating = function.Arity == 2;
            var shortRow = function.Clauses[^4];
            var longRow = function.Clauses[^3];
            var ordinary = function.Clauses[^2];
            var empty = function.Clauses[^1];
            if (shortRow.Patterns[0] is not BitPattern { Segments: [var one, var suffix] }
                || longRow.Patterns[0] is not BitPattern { Segments: [var two, var repeated, var rest] }
                || ordinary.Patterns[0] is not BitPattern { Segments: [var octet, var tail] }
                || empty.Patterns[0] is not BitPattern { Segments: [] }
                || !ReadByteValue(one, out var end) || !ReadByteValue(two, out var prefix)
                || !ReadByteValue(repeated, out var next) || end != next || prefix <= end || !IsUnsignedByte(octet.Specification)
                || ReadBinaryTailBinding(suffix) is not { } shortTail || ReadBinaryTailBinding(rest) is not { } longTail
                || ReadBinaryTailBinding(tail) is not { } remaining || octet.Value is not Pattern.Variable value
                || ordinary.Body is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable consumed, ..] } recur
                || consumed.Name != remaining.Name || recur.Function != function.Name || recur.Arguments.Count != function.Arity)
            {
                return false;
            }

            Expr.Bits? append = null;
            Atom? tag = null;
            long minimum = 0;
            if (accumulating)
            {
                if (!ReturnsSuffix(shortRow, shortTail) || !ReturnsSuffix(longRow, longTail)
                    || ordinary.Patterns[1] is not Pattern.Variable accumulator || !DistinctBindings(accumulator, value, remaining)
                    || recur.Arguments[1] is not Expr.Bits
                    {
                        Segments: [
                        { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null, Value: Expr.Variable current },
                        { Value: Expr.Variable item } part]
                    } bits || !IsUnsignedByte(part)
                    || current.Name != accumulator.Name || item.Name != value.Name
                    || empty.Patterns[1] is not Pattern.Variable final || !DistinctBindings(final)
                    || empty.Body is not Expr.Tuple { Items: [Expr.Variable returned, Expr.Bits { Segments: [] }] }
                    || returned.Name != final.Name || !HasOnlyLocalCalls(
                        function,
                        2,
                        (caller, call) =>
                        ReferenceEquals(call, recur) || IsWritableSeed(caller, call)
                        || ReferenceEquals(ReadRangeCollection(caller)?.Split, call)
                    ))
                {
                    return false;
                }

                append = bits;
            }
            else
            {
                if (function.Clauses[0] is not
                    {
                        Patterns: [Pattern.Variable input, Pattern.Variable index, Pattern.Variable stop],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable output] }
                    }
                    || !DistinctBindings(input, index) || index.Name != stop.Name || input.Name != output.Name
                    || !IsWildcard(value) || !IsWildcard(empty.Patterns[1]) || !IsWildcard(empty.Patterns[2])
                    || empty.Body is not Expr.Literal || !IsCounterEdge(shortRow, shortTail, true)
                    || !IsCounterEdge(longRow, longTail, true) || !IsCounterEdge(ordinary, remaining, false)
                    || !ReadScanMinimum(function, out minimum))
                {
                    return false;
                }

                tag = success;
            }

            int context = function.Arity;
            int saved = accumulating ? 0 : context + 1;
            int inputByte = context + 1;
            int resume = context + 2;
            int longer = Label();
            int shorter = Label();
            int more = Label();
            int finish = Label();
            int invalid = accumulating ? Label() : failure;
            if (tag is not null)
            {
                int proceed = Label();
                owner.Op(ExactEqualTest, LabelTag, proceed);
                owner.EmitTypedRegister(2, NumberTypeBits);
                owner.EmitTypedRegister(1, IntegerTypeBits, lower: minimum);
                EmitOwnedRecordHeap(3, 1);
                EmitResultWrapper(tag, XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
                Mark(proceed);
            }

            owner.Op(StartBinaryMatch, LabelTag, failure);
            X(0);
            U(context);
            X(context);
            Save(saved, context + 1);
            int width = BitSyntaxDefaults.BinaryUnit;
            EmitBitMatchHeader(
                context,
                finish,
                9,
                width,
                BitSyntaxDefaults.BitStringUnit
            );
            owner.Operand(AtomTag, owner.Intern(BitSegmentTypes.Integer));
            U(context + 1);
            owner.LiteralOperand(Nil.Value);
            U(width);
            U(BitSyntaxDefaults.NumericUnit);
            X(inputByte);
            Save(resume, resume);
            owner.EmitMembershipSelect(
                inputByte,
                more,
                [((Term)Term.I(end), shorter), (Term.I(prefix), longer)],
                IntegerTypeBits,
                (byte.MinValue, byte.MaxValue)
            );
            Mark(longer);
            EmitBitMatchHeader(
                context,
                more,
                11,
                width,
                width
            );
            EmitFixedBitEquality(width, end);
            Tail();
            Complete(longRow);
            Mark(shorter);
            EmitBitMatchHeader(
                context,
                invalid,
                7,
                0,
                width
            );
            Tail();
            Complete(shortRow);
            Mark(more);
            Restore(resume);
            EmitBitMatchHeader(
                context,
                invalid,
                accumulating ? 3 : 7,
                0,
                width
            );
            if (append is not null)
            {
                var previous = location;
                owner.EmitArithmeticLine(append.SourceLine, ref previous);
                owner.BeginBinaryConstruction(
                    0,
                    resume + 1,
                    width,
                    1,
                    2
                );
                owner.EmitBinarySegmentPrefix(
                    BinaryPrivateAppendSegment,
                    1,
                    width,
                    BitByteOrders.Big
                );
                // Every external edge initializes a writable binary and each step adds a byte.
                owner.EmitTypedRegister(1, MatchableTypeBits, unit: width);
                owner.LiteralOperand(Term.A(BitSizeAtoms.All));
                owner.EmitBinarySegmentPrefix(
                    BitSegmentTypes.Integer,
                    2,
                    BitSyntaxDefaults.NumericUnit,
                    BitByteOrders.Big
                );
                owner.EmitTypedRegister(
                    inputByte,
                    IntegerTypeBits,
                    byte.MinValue,
                    byte.MaxValue
                );
                owner.LiteralOperand(Term.I(width));
                Restore(resume);
                owner.MoveRegister(
                    XRegisterTag,
                    context,
                    XRegisterTag,
                    0
                );
            }
            else
            {
                Tail();
            }

            EmitPreparedTail(recur, location);
            Mark(finish);
            Restore(saved);
            EmitBitMatchHeader(
                context,
                invalid,
                2,
                0,
                null
            );
            if (accumulating)
            {
                Pair(true);
                Mark(invalid);
                Restore(saved);
                owner.Op(GetBinaryTail, XRegisterTag, context);
                X(0);
                U(context + 1);
                JumpTo(failure);
            }
            else
            {
                owner.EmitLiteralReturn(((Expr.Literal)empty.Body).Value);
            }

            return true;

            void X(int index) => owner.Operand(XRegisterTag, index);

            void U(int index) => owner.Operand(BeamWire.UnsignedTag, index);

            void Save(int register, int live)
            {
                owner.Op(GetBinaryPosition, XRegisterTag, context);
                X(register);
                U(live);
            }

            void Restore(int register)
            {
                owner.Op(SetBinaryPosition, XRegisterTag, context);
                X(register);
            }

            void Tail()
            {
                owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
                U(context + 1);
                U(width);
                X(0);
            }

            void Pair(bool atEnd)
            {
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                X(1);
                if (atEnd)
                {
                    owner.LiteralOperand(new BitString([]));
                }
                else
                {
                    X(0);
                }

                owner.instructions.WriteByte(Return);
            }

            void Complete(Clause row)
            {
                if (accumulating)
                {
                    Pair(false);

                    return;
                }

                var call = (Expr.Call)row.Body;
                EmitCounterStep(
                    (Expr.Binary)call.Arguments[1],
                    1,
                    1,
                    minimum,
                    3
                );
                EmitPreparedTail(call, location);
            }

            static bool ReadByteValue(BitPatternSegment segment, out byte result)
            {
                result = 0;
                if (!IsUnsignedByte(segment.Specification) || segment.Value is not Pattern.Literal { Value: Integer literal }
                    || literal.Value < byte.MinValue || literal.Value > byte.MaxValue)
                {
                    return false;
                }

                result = (byte)literal.Value;

                return true;
            }

            static bool ReturnsSuffix(Clause row, Pattern.Variable suffix) =>
                row.Patterns[1] is Pattern.Variable acc && DistinctBindings(acc, suffix)
                && row.Body is Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second] }
                && first.Name == acc.Name && second.Name == suffix.Name;

            bool IsCounterEdge(Clause row, Pattern.Variable suffix, bool advance) =>
                row.Patterns is [_, Pattern.Variable counter, Pattern.Variable bound] && DistinctBindings(counter, bound, suffix)
                && row.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable data, var step, Expr.Variable limit] } call
                && call.Function == function.Name && data.Name == suffix.Name && limit.Name == bound.Name
                && (advance ? IsPositiveIncrement(step, counter.Name) : step is Expr.Variable same && same.Name == counter.Name);
        }

        private bool ReadScanMinimum(FunctionDefinition function, out long minimum)
        {
            long lower = long.MaxValue;
            bool seeded = false;
            bool valid = HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
            {
                if ((caller.Name, caller.Arity) == (function.Name, function.Arity))
                {
                    return true;
                }

                if (call.Arguments is not [_, Expr.Literal { Value: Integer start },
                    Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus }]
                    || start.Value < long.MinValue || start.Value > long.MaxValue)
                {
                    return false;
                }

                lower = Math.Min(lower, (long)start.Value);
                seeded = true;

                return true;
            }
            );

            minimum = lower;

            return valid && seeded;
        }

        private sealed record DelimiterClause(
            BitPattern Input,
            Pattern.Variable Current,
            Pattern.Variable Accumulator,
            Expr Body
        );
        private sealed record DelimiterContinuation(Atom Module, Atom Function, BitString Prefix);
        private sealed record DelimiterPlan(
            byte[] Prefix,
            DelimiterContinuation Continuation,
            Atom ResultTag,
            Expr.Call Accepted,
            Expr.Call Continued
        );

        private bool TryEmitPositionedDelimiters(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || function.Arity != 3 || function.Clauses.Count != 8 || owner.OnLoadFunction is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            var clauses = new List<DelimiterClause>();
            foreach (Clause clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [BitPattern bits, Pattern.Variable current, Pattern.Variable accumulator]
                    } || !DistinctBindings(current, accumulator))
                {
                    return false;
                }

                clauses.Add(new(
                    bits,
                    current,
                    accumulator,
                    clause.Body
                ));
            }

            if (clauses[0].Input.Segments.Count != 0
                || ReadDelimiterContinuation(clauses[0], []) is not { } empty
                || ReadBinaryLiteral(clauses[1].Input) is not [var first, var second]
                || ReadBinaryLiteral(clauses[2].Input) is not [var shortByte]
                || second != shortByte || first <= second
                || ReadDelimiterPlan(
                    function,
                    [first, second],
                    clauses[1],
                    clauses[3],
                    clauses[5]
                ) is not { } longer
                || ReadDelimiterPlan(
                    function,
                    [second],
                    clauses[2],
                    clauses[4],
                    clauses[6]
                ) is not { } shorter
                || !IsDelimiterFallback(function, clauses[7])
                || !HasBinaryLocalArgument(function, binaryRecursion: null))
            {
                return false;
            }

            int functionInfo = owner.nextLabel - 2;
            int select = Label();
            int longPrefix = Label();
            int longRepeat = Label();
            int longContinue = Label();
            int shortPrefix = Label();
            int shortRepeat = Label();
            int shortContinue = Label();
            int ordinary = Label();
            int invalid = Label();

            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            Unsigned(3);
            X(0);
            X(0);
            SavePosition(3, 3);
            ExactEnd(select, empty);

            Mark(select);
            ReadByte(3, 3, invalid);
            SavePosition(4, 4);
            owner.EmitMembershipSelect(
                3,
                ordinary,
                [((Term)Term.I(second), shortPrefix), (Term.I(first), longPrefix)],
                IntegerTypeBits,
                (byte.MinValue, byte.MaxValue)
            );

            Mark(longPrefix);
            MatchByte(second, ordinary);
            SavePosition(3, 3);
            ExactEnd(longRepeat, longer.Continuation);
            Mark(longRepeat);
            ReadByte(4, 4, longContinue);
            CompareByte(4, first, longContinue);
            MatchByte(second, longContinue);
            EmitAccepted(longer);
            Mark(longContinue);
            EmitContinued(longer, position: 3);

            Mark(shortPrefix);
            ExactEnd(shortRepeat, shorter.Continuation);
            Mark(shortRepeat);
            ReadByte(3, 5, shortContinue);
            CompareByte(3, second, shortContinue);
            EmitAccepted(shorter);
            Mark(shortContinue);
            EmitContinued(shorter, position: 4);

            Mark(ordinary);
            Heap(ConsHeapWords, 5);
            owner.Op(PutList, XRegisterTag, 3);
            X(1);
            X(1);
            RestorePosition(XRegisterTag, 0, 4);
            EmitTailLocal(entry, arity: 3, frame: null);

            Mark(invalid);
            RestorePosition(XRegisterTag, 0, 3);
            GetTail(XRegisterTag, 0, 3);
            owner.Op(Jump, LabelTag, functionInfo);

            return true;

            void ExactEnd(int failure, DelimiterContinuation continuation)
            {
                EmitBitMatchHeader(
                    0,
                    failure,
                    2,
                    0,
                    tailUnit: null
                );
                Heap(3 * ConsHeapWords + 4, 3);
                owner.Op(PutList, XRegisterTag, 2);
                owner.LiteralOperand(Nil.Value);
                X(0);
                owner.Op(PutList, XRegisterTag, 1);
                X(0);
                X(0);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(continuation.Prefix);
                X(0);
                X(0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(continuation.Module);
                owner.LiteralOperand(continuation.Function);
                X(0);
                owner.instructions.WriteByte(Return);
            }

            void ReadByte(int destination, int live, int failure)
            {
                EmitBitMatchHeader(
                    0,
                    failure,
                    9,
                    BitSyntaxDefaults.BinaryUnit,
                    BitSyntaxDefaults.BitStringUnit
                );
                owner.Operand(AtomTag, owner.Intern(BitSegmentTypes.Integer));
                Unsigned(live);
                owner.LiteralOperand(Nil.Value);
                Unsigned(BitSyntaxDefaults.BinaryUnit);
                Unsigned(BitSyntaxDefaults.NumericUnit);
                X(destination);
            }

            void MatchByte(byte value, int failure)
            {
                const int ensureAtLeastOperands = 3;
                const int fixedEqualityOperands = 4;
                EmitBitMatchHeader(
                    0,
                    failure,
                    ensureAtLeastOperands + fixedEqualityOperands,
                    BitSyntaxDefaults.BinaryUnit,
                    BitSyntaxDefaults.BitStringUnit
                );
                EmitFixedBitEquality(BitSyntaxDefaults.BinaryUnit, value);
            }

            void CompareByte(int register, byte value, int failure)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.EmitTypedRegister(
                    register,
                    IntegerTypeBits,
                    byte.MinValue,
                    byte.MaxValue
                );
                owner.LiteralOperand(Term.I(value));
            }

            void EmitAccepted(DelimiterPlan plan)
            {
                EmitFrameAllocation(arity: 3, size: 2);
                EmitFrameInitialization(0, 1);
                Save(2, 1);
                GetTail(YRegisterTag, 0, 2);
                Heap(plan.Prefix.Length * ConsHeapWords, 2);
                EmitReverse(plan.Prefix, plan.Accepted);
                Heap(ConsHeapWords + 6, 1);
                PrependResult(1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                X(0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(plan.ResultTag);
                X(0);
                owner.EmitFrameReturn(2);
            }

            void EmitContinued(DelimiterPlan plan, int position)
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 3);
                Unsigned(plan.Prefix.Length * ConsHeapWords);
                Unsigned(position + 1);
                Save(position, 0);
                Save(0, 1);
                Save(2, 2);
                EmitReverse(plan.Prefix, plan.Continued);
                Heap(ConsHeapWords, 1);
                PrependResult(2, 2);
                RestorePosition(YRegisterTag, 1, 0);
                owner.EmitConstant(Nil.Value, 1);
                owner.MoveToX0(YRegisterTag, 1);
                EmitTailLocal(entry, arity: 3, frame: 3);
            }

            void EmitReverse(byte[] bytes, Expr.Call reverse)
            {
                int tail = 1;
                foreach (byte value in bytes)
                {
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(Term.I(value));
                    X(tail);
                    X(0);
                    tail = 0;
                }

                owner.EmitCallLine(reverse, location);
                owner.Op(ExternalCall, BeamWire.UnsignedTag, 1);
                Unsigned(owner.Import(ListModuleNames.Module, ListModuleNames.Reverse, 1));
            }

            void PrependResult(int tail, int destination)
            {
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, tail);
                X(destination);
            }

            void SavePosition(int destination, int live)
            {
                owner.Op(GetBinaryPosition, XRegisterTag, 0);
                X(destination);
                Unsigned(live);
            }

            void RestorePosition(int tag, int context, int position)
            {
                owner.Op(SetBinaryPosition, tag, context);
                owner.Operand(tag, position);
            }

            void GetTail(int tag, int destination, int live)
            {
                owner.Op(GetBinaryTail, XRegisterTag, 0);
                owner.Operand(tag, destination);
                Unsigned(live);
            }

            void Save(int from, int to) => owner.MoveRegister(
                XRegisterTag,
                from,
                YRegisterTag,
                to
            );

            void Heap(int words, int live)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, words);
                Unsigned(live);
            }

            void X(int register) => owner.Operand(XRegisterTag, register);

            void Unsigned(int value) => owner.Operand(BeamWire.UnsignedTag, value);
        }

        private static DelimiterContinuation? ReadDelimiterContinuation(DelimiterClause clause, byte[] expected)
        {
            if (clause.Body is not Expr.Tuple
                {
                    Items:
                    [
                        Expr.Literal { Value: Atom owner }, Expr.Literal { Value: Atom target },
                        Expr.List { Items: [var literal, Expr.Variable current, Expr.Variable accumulator], Tail: null }
                    ]
                } || current.Name != clause.Current.Name || accumulator.Name != clause.Accumulator.Name
                || !AttributeLiteral.TryNormalizeConstant(literal, out var value) || value is not BitString prefix
                || !prefix.Equals(new BitString(expected)))
            {
                return null;
            }

            return new(owner, target, prefix);
        }

        private static DelimiterPlan? ReadDelimiterPlan(
            FunctionDefinition function,
            byte[] prefix,
            DelimiterClause exact,
            DelimiterClause accepted,
            DelimiterClause continued
        )
        {
            byte[] repeated = [.. prefix, .. prefix];
            if (ReadDelimiterContinuation(exact, prefix) is not { } continuation
                || ReadDelimiterTail(accepted, repeated) is not { } acceptedTail
                || ReadDelimiterTail(continued, prefix) is not { } continuedTail
                || accepted.Body is not Expr.Tuple
                {
                    Items:
                    [
                        Expr.Literal { Value: Atom tag },
                        Expr.Tuple
                    {
                        Items: [Expr.List { Items: [Expr.Call acceptedReverse], Tail: Expr.Variable remaining }, Expr.Variable result]
                    }
                    ]
                } || remaining.Name != accepted.Accumulator.Name || result.Name != acceptedTail.Name
                || continued.Body is not Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable next, var empty, Expr.List { Items: [Expr.Call continuedReverse], Tail: Expr.Variable previous }]
                } recur || recur.Function != function.Name || next.Name != continuedTail.Name
                || previous.Name != continued.Accumulator.Name || !AttributeLiteral.TryNormalizeConstant(empty, out var nil) || nil is not Nil
                || !IsDelimiterReverse(acceptedReverse, accepted.Current.Name, prefix)
                || !IsDelimiterReverse(continuedReverse, continued.Current.Name, prefix))
            {
                return null;
            }

            return new(
                prefix,
                continuation,
                tag,
                acceptedReverse,
                continuedReverse
            );
        }

        private static Pattern.Variable? ReadDelimiterTail(DelimiterClause clause, byte[] prefix)
        {
            if (clause.Input.Segments.Count != prefix.Length + 1
                || ReadBinaryTailBinding(clause.Input.Segments[^1]) is not { } tail
                || !DistinctBindings(clause.Current, clause.Accumulator, tail))
            {
                return null;
            }

            for (int index = 0; index < prefix.Length; index++)
            {
                BitPatternSegment segment = clause.Input.Segments[index];
                if (!IsUnsignedByte(segment.Specification) || segment.Value is not Pattern.Literal { Value: Integer value }
                    || value.Value != prefix[index])
                {
                    return null;
                }
            }

            return tail;
        }

        private static bool IsDelimiterReverse(Expr.Call call, string current, byte[] prefix) =>
            call is
            {
                Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                Arguments: [Expr.List { Items: var bytes, Tail: Expr.Variable tail }]
            } && tail.Name == current && bytes.Count == prefix.Length
            && bytes.Zip(prefix.Reverse(), (value, expected) => value is Expr.Literal { Value: Integer known }
                && known.Value == expected).All(equal => equal);

        private static bool IsDelimiterFallback(FunctionDefinition function, DelimiterClause clause) =>
            clause.Input.Segments is [var head, var suffix]
            && head.Value is Pattern.Variable octet && IsUnsignedByte(head.Specification)
            && ReadBinaryTailBinding(suffix) is { } tail && DistinctBindings(
                clause.Current,
                clause.Accumulator,
                octet,
                tail
            )
            && clause.Body is Expr.Call
            {
                Module: null, DynamicRemote: false,
                Arguments:
                [
                    Expr.Variable rest, Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable current }, Expr.Variable accumulator
                ]
            } recur && recur.Function == function.Name && value.Name == octet.Name && rest.Name == tail.Name
            && current.Name == clause.Current.Name && accumulator.Name == clause.Accumulator.Name;
    }
}
