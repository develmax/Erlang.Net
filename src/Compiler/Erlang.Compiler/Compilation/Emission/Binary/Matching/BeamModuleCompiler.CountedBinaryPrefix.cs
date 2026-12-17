using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition>? cursorDefinitions;
    private HashSet<(string Name, int Arity)>? cursorInputs;

    [Flags]
    private enum CursorFact
    {
        Unknown = 0,
        BitString = 1,
        PairWithBitStringTail = 2,
        PairWithBitStringHead = 4,
        NoReturn = BitString | PairWithBitStringTail | PairWithBitStringHead
    }

    // Only successful returns contribute to a caller. Start recursive
    // results at no return and intersect the guarantees of each new path.
    // Unknown callers and escaped functions start with no argument facts.
    private bool HasCursorInput(
        FunctionDefinition function,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> definitions
    )
    {
        if (sourceModule?.DeclaredNifs is { Count: > 0 } || OnLoadFunction is not null)
        {
            return false;
        }

        if (!ReferenceEquals(cursorDefinitions, definitions) || cursorInputs is null)
        {
            cursorInputs = InferCursorInputs(definitions);
            cursorDefinitions = definitions;
        }

        return cursorInputs.Contains((function.Name, function.Arity));
    }

    private HashSet<(string Name, int Arity)> InferCursorInputs(
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> definitions
    )
    {
        var first = new HashSet<(string Name, int Arity)>();
        var second = new HashSet<(string Name, int Arity)>();
        var escapes = exportedFunctions.ToHashSet();
        var sites = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
        var results = new Dictionary<(string Name, int Arity), CursorFact>();
        foreach (var (key, definition) in definitions)
        {
            results[key] = definition.IsInlineFailure ? CursorFact.Unknown : CursorFact.NoReturn;
            foreach (var item in LocalFunctionEntries.ClauseExpressions(definition.Clauses).SelectMany(LocalFunctionEntries.Walk))
            {
                if (item is Expr.FunctionReference reference)
                {
                    escapes.Add((reference.Name, reference.Arity));
                }
                else if (item is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: > 0 } call)
                {
                    var target = (call.Function, call.Arguments.Count);
                    sites.Add(call);
                    first.Add(target);
                    if (call.Arguments.Count > 1)
                    {
                        second.Add(target);
                    }
                }
            }
        }

        first.ExceptWith(escapes);
        second.ExceptWith(escapes);
        var visited = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
        bool changed;
        do
        {
            visited.Clear();
            changed = false;
            foreach (var (key, definition) in definitions)
            {
                var returned = results[key];
                foreach (var clause in definition.Clauses)
                {
                    var scope = new Dictionary<string, CursorFact>(StringComparer.Ordinal);
                    for (int i = 0; i < clause.Patterns.Count; i++)
                    {
                        bool bits = i == 0 && first.Contains(key) || i == 1 && second.Contains(key);
                        Bind(clause.Patterns[i], bits ? CursorFact.BitString : CursorFact.Unknown, scope);
                    }

                    returned &= Read(clause.Body, scope);
                }

                if (results[key] != returned)
                {
                    results[key] = returned;
                    changed = true;
                }
            }

            // Calls in unsupported expressions (including captured bodies)
            // are possible entry points. Never infer a type by skipping one.
            foreach (var call in sites)
            {
                if (!visited.Contains(call))
                {
                    var key = (call.Function, call.Arguments.Count);
                    changed |= first.Remove(key);
                    changed |= second.Remove(key);
                }
            }
        }
        while (changed);

        return first;

        CursorFact Read(Expr expression, Dictionary<string, CursorFact> scope)
        {
            switch (expression)
            {
                case Expr.Literal { Value: BitString } or Expr.Bits:
                    return CursorFact.BitString;
                case Expr.Variable variable:
                    return scope.GetValueOrDefault(variable.Name);
                case Expr.Block block:
                    return Read(block.Body, scope);
                case Expr.Sequence sequence:
                    var last = CursorFact.Unknown;
                    foreach (var step in sequence.Items)
                    {
                        last = Read(step, scope);
                    }

                    return last;
                case Expr.Match match:
                    var value = Read(match.Value, scope);
                    Bind(match.Pattern, value, scope);

                    return match.Pattern is BitPattern ? CursorFact.BitString : value;
                case Expr.Tuple { Items: [var head, var tail] }:
                    var fields = CursorFact.Unknown;
                    if ((Read(head, scope) & CursorFact.BitString) != 0)
                    {
                        fields |= CursorFact.PairWithBitStringHead;
                    }
                    if ((Read(tail, scope) & CursorFact.BitString) != 0)
                    {
                        fields |= CursorFact.PairWithBitStringTail;
                    }

                    return fields;
                case Expr.Case decision:
                    var subject = Read(decision.Value, scope);
                    var joined = CursorFact.NoReturn;
                    foreach (var row in decision.Clauses)
                    {
                        var branch = new Dictionary<string, CursorFact>(scope, StringComparer.Ordinal);
                        if (row.Patterns is [var pattern])
                        {
                            Bind(pattern, subject, branch);
                        }

                        joined &= Read(row.Body, branch);
                    }

                    return joined;
                case Expr.If condition:
                    var answer = CursorFact.NoReturn;
                    foreach (var row in condition.Clauses)
                    {
                        answer &= Read(row.Body, new Dictionary<string, CursorFact>(scope, StringComparer.Ordinal));
                    }

                    return answer;
                case Expr.Call { Module: null, DynamicRemote: false } call:
                    var key = (call.Function, call.Arguments.Count);
                    visited.Add(call);
                    for (int i = 0; i < call.Arguments.Count; i++)
                    {
                        var arg = Read(call.Arguments[i], scope);
                        if ((arg & CursorFact.BitString) == 0)
                        {
                            if (i == 0)
                            {
                                changed |= first.Remove(key);
                            }
                            else if (i == 1)
                            {
                                changed |= second.Remove(key);
                            }
                        }
                    }

                    return results.GetValueOrDefault(key);
                default:
                    return CursorFact.Unknown;
            }
        }

        static void Bind(Pattern pattern, CursorFact value, Dictionary<string, CursorFact> scope)
        {
            switch (pattern)
            {
                case Pattern.Variable variable when variable.Name != VariableScopeNames.Wildcard:
                    scope[variable.Name] = value;
                    break;
                case Pattern.Tuple { Items: [var first, var second] }:
                    if ((value & CursorFact.PairWithBitStringHead) != 0)
                    {
                        Bind(first, CursorFact.BitString, scope);
                    }
                    if ((value & CursorFact.PairWithBitStringTail) != 0)
                    {
                        Bind(second, CursorFact.BitString, scope);
                    }

                    break;
                case BitPattern bits:
                    foreach (var part in bits.Segments)
                    {
                        if (part.Specification.Type == BitSegmentTypes.Binary
                            && part.Value is Pattern.Variable name && name.Name != VariableScopeNames.Wildcard)
                        {
                            scope[name.Name] = CursorFact.BitString;
                        }
                    }

                    break;
            }
        }
    }

    private sealed partial class GeneralEmitter
    {
        private sealed record LengthHeader(
            Erlang.Pattern.Variable Input,
            Erlang.Pattern.Variable Length,
            BitSegment Size,
            int LengthBits,
            long Minimum,
            long Maximum,
            int PrefixBits,
            long Prefix,
            int Skipped
        )
        {
            internal int Bits => PrefixBits + Skipped + LengthBits;
        }

        private static LengthHeader? ReadLengthHeader(Clause row)
        {
            if (row.Patterns[0] is not AliasPattern alias
                || !TryReadPatternAlias(alias, out var input, out var shape)
                || shape is not BitPattern { Segments: [.., var size, var rest] } bits
                || size.Value is not Erlang.Pattern.Variable length || !DistinctBindings(input, length)
                || !ReadUnsignedWidth(size.Specification, out int width)
                || ReadBinaryTailBinding(rest) is not { Name: VariableScopeNames.Wildcard }
                || row.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual,
                    Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer minimum }
                }
                || tested.Name != length.Name || minimum.Value < 0 || minimum.Value >= (1L << width))
            {
                return null;
            }

            long prefix = 0;
            int fixedBits = 0;
            int skipped = 0;
            foreach (var part in bits.Segments.Take(bits.Segments.Count - 2))
            {
                if (part.Specification is not
                    {
                        Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit,
                        Endian: BitByteOrders.Big, Signed: false, IsStringLiteral: false
                    }
                    || FixedSize(part.Specification) is not int count || count <= 0
                    || count > sizeof(long) * ByteMatrixWidth - fixedBits - skipped)
                {
                    return null;
                }

                if (IsEffectWildcard(part.Value))
                {
                    skipped += count;
                }
                else if (skipped == 0 && fixedBits + count < sizeof(long) * ByteMatrixWidth
                    && part.Value is Erlang.Pattern.Literal { Value: Integer key } && key.Value >= 0 && key.Value < (1L << count))
                {
                    prefix = (prefix << count) | (long)key.Value;
                    fixedBits += count;
                }
                else
                {
                    return null;
                }
            }

            return new LengthHeader(
                input,
                length,
                size.Specification,
                width,
                (long)minimum.Value,
                (1L << width) - 1,
                fixedBits,
                prefix,
                skipped
            );
        }

        // Only real incoming calls establish the initial argument types.
        // A recursive tail preserves byte alignment and integer subtraction.
        private bool HasAlignedLengthInputs(FunctionDefinition function, Expr.Call recurse, Atom unlimited)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                2,
                (_, call) =>
            {
                if (ReferenceEquals(call, recurse))
                {
                    return true;
                }

                if (call.Arguments is not [Expr.Call bytes, Expr.Call limit] || !HasOrdinaryClosedTryTarget(bytes)
                    || !HasOrdinaryClosedTryTarget(limit)
                    || !localFunctions.TryGetValue((bytes.Function, bytes.Arguments.Count), out var producer)
                    || !localFunctions.TryGetValue((limit.Function, limit.Arguments.Count), out var selector)
                    || !CanEmitClosedTryTuple(producer) || !CanEmitClosedTryTuple(selector)
                    || !producer.Clauses.All(BinaryOrAtom) || !selector.Clauses.All(IntegerOrSentinel))
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            ) && seeded;

            static bool BinaryOrAtom(Clause row)
            {
                if (row.Body is Expr.Literal { Value: Atom })
                {
                    return true;
                }

                return row.Body is Expr.Variable value && row.Patterns is [BitPattern { Segments: [.., var last] }]
                    && ReadBinaryTailBinding(last) is { } bound && value.Name == bound.Name;
            }

            bool IntegerOrSentinel(Clause row)
            {
                if (row.Body is Expr.Literal { Value: Atom atom })
                {
                    return atom.Equals(unlimited);
                }

                Expr? guard = row.Guard;
                while (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    guard = both.Left;
                }

                return row.Body is Expr.Variable result && guard is Expr.Call
                {
                    Function: AutoImportNames.IsInteger,
                    Arguments: [Expr.Variable tested], DynamicRemote: false
                } check
                    && result.Name == tested.Name && owner.ResolvesErlangBif(check);
            }
        }

        private bool TryEmitAlignedLengthScan(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity != 2 || function.Clauses is not [
                { Guard: null, Patterns: [var ignored, Erlang.Pattern.Literal { Value: Integer stop }], Body: Expr.Literal terminal },
                    var accepted, var skipped,
                { Guard: null, Patterns: [var any, var other], Body: Expr.Literal fallback }]
                || !IsEffectWildcard(ignored) || !IsEffectWildcard(any) || !IsEffectWildcard(other)
                || !IsEffectWildcard(accepted.Patterns[1]) || !terminal.Value.Equals(fallback.Value)
                || ReadLengthHeader(accepted) is not { } hit || ReadLengthHeader(skipped) is not { } miss
                || hit.PrefixBits <= ByteMatrixWidth || miss.PrefixBits != 0 || hit.Bits % ByteMatrixWidth != 0
                || miss.Bits != hit.Bits || hit.Skipped == 0 || miss.Bits % ByteMatrixWidth != 0
                || skipped.Patterns[1] is not Erlang.Pattern.Variable count
                || accepted.Body is not Expr.Case
                {
                    Value: Expr.Variable packet, Clauses: [
                    {
                        Guard: null, Patterns: [BitPattern { Segments: [var slice, var unused] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Value: Expr.Variable input, Pattern: BitPattern { Segments: [var header, var payload] } } match,
                            Expr.Call { Arguments: [Expr.Variable data] } consume
                        ]
                        }
                    },
                    var noSlice]
                }
                || packet.Name != hit.Input.Name || !IsSizedCursorSegment(slice, BitSegmentTypes.Binary, hit.Length.Name)
                || slice.Value is not Erlang.Pattern.Variable chunk || input.Name != chunk.Name
                || ReadBinaryTailBinding(unused) is not { Name: VariableScopeNames.Wildcard }
                || !IsEffectWildcard(header.Value) || !IsByteString(header.Specification)
                || FixedSize(header.Specification) is not int bytes || bytes <= 0
                || ReadBinaryTailBinding(payload) is not { } result || result.Name != data.Name
                || !DistinctBindings(
                    hit.Input,
                    hit.Length,
                    chunk,
                    result
                ) || !HasOrdinaryClosedTryTarget(consume)
                || !IsMiss(noSlice, terminal.Value)
                || skipped.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable padding, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Remainder, Right: Expr.Literal { Value: Integer divisor },
                            Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Literal { Value: Integer span },
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Remainder, Left: Expr.Variable size,
                                    Right: Expr.Literal { Value: Integer modulo }
                                } rem
                            }
                        }
                    },
                    Expr.Case
                    {
                        Value: Expr.Variable original, Clauses: [
                        {
                            Guard: null, Patterns: [BitPattern { Segments: [var first, var second, var suffix] }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable next, Expr.If
                                {
                                    Clauses: [
                                    {
                                        Guard: Expr.Binary
                                        {
                                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                            Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom sentinel }
                                        }, Body: Expr.Variable unchanged
                                    },
                                    {
                                        Guard: var always, Body: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus, Left: Expr.Variable remaining,
                                            Right: Expr.Literal { Value: Integer amount }
                                        } decrease
                                    }
                            ]
                                }]
                            } recur
                        },
                        var noRest]
                    }
                ]
                }
                || !divisor.Equals(span) || !divisor.Equals(modulo) || divisor.Value < 2 || divisor.Value > int.MaxValue
                || size.Name != miss.Length.Name || original.Name != miss.Input.Name
                || !IsEffectWildcard(first.Value) || !IsEffectWildcard(second.Value)
                || !IsSizedCursorSegment(first, BitSegmentTypes.Binary, miss.Length.Name)
                || !IsSizedCursorSegment(second, BitSegmentTypes.Binary, padding.Name)
                || ReadBinaryTailBinding(suffix) is not { } rest || next.Name != rest.Name
                || !DistinctBindings(
                    miss.Input,
                    miss.Length,
                    count,
                    padding,
                    rest
                )
                || !IsDefaultGuard(always) || tested.Name != count.Name || unchanged.Name != count.Name
                || remaining.Name != count.Name || recur.Function != function.Name || !IsMiss(noRest, terminal.Value)
                || !HasAlignedLengthInputs(function, recur, sentinel))
            {
                return false;
            }

            int retry = Label();
            int loop = Label();
            int end = Label();
            int failure = Label();
            int alignment = (int)divisor.Value;
            owner.Op(ExactNotEqualTest, LabelTag, end);
            owner.EmitTypedRegister(1, AtomTypeBits | IntegerTypeBits);
            owner.LiteralOperand(stop);
            owner.Op(StartBinaryMatch, LabelTag, end);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            SaveScanPosition(0, 2);

            // Factor out one octet before matching the remaining literal bits.
            ReadScanOctet(
                0,
                3,
                retry,
                3
            );
            int residual = hit.PrefixBits - ByteMatrixWidth;
            EmitScanKey(3, (byte)(hit.Prefix >> residual), retry);
            MatchLength(hit, residual, retry);
            RestoreInput();
            owner.Op(GetBinarySegment, LabelTag, end);
            owner.EmitMatchContext(0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            SizeOperands(hit);
            owner.Operand(XRegisterTag, 0);
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBitMatchHeader(
                1,
                failure,
                9,
                bytes * ByteMatrixWidth,
                BitSyntaxDefaults.BitStringUnit
            );
            EmitBinaryPrefixSkip(bytes * ByteMatrixWidth);
            EmitByteTailOperands(2, 0, BitSyntaxDefaults.BitStringUnit);
            EmitPreparedTail(consume, location);

            // Retry only on a header or guard miss. A failure inside the case
            // expression has already committed to that clause.
            Mark(retry);
            RestoreInput();
            MatchLength(miss, 0, end);
            var at = location;
            owner.EmitArithmeticLine(rem.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Remainder, 4);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                miss.Minimum,
                miss.Maximum
            );
            owner.LiteralOperand(divisor);
            owner.Operand(XRegisterTag, 4);
            EmitCheckedArithmetic(ErlangOperators.Minus, 5);
            owner.LiteralOperand(span);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                alignment - 1
            );
            owner.Operand(XRegisterTag, 4);
            EmitCheckedArithmetic(ErlangOperators.Remainder, 5);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                1,
                alignment
            );
            owner.LiteralOperand(modulo);
            owner.Operand(XRegisterTag, 4);
            RestoreInput();
            owner.Op(SkipBinaryBits, LabelTag, end);
            owner.EmitMatchContext(0);
            SizeOperands(miss);
            owner.Op(SkipBinaryBits, LabelTag, end);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                alignment - 1
            );
            owner.Operand(BeamWire.UnsignedTag, ByteMatrixWidth);
            owner.Operand(BeamWire.UnsignedTag, 0);
            EmitScanSuffix(
                0,
                0,
                2,
                XRegisterTag
            );
            owner.Op(ExactNotEqualTest, LabelTag, loop);
            owner.EmitTypedRegister(1, AtomTypeBits | IntegerTypeBits);
            owner.LiteralOperand(sentinel);
            owner.EmitArithmeticLine(decrease.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Minus, 2);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(amount);
            owner.Operand(XRegisterTag, 1);
            Mark(loop);
            EmitPreparedTail(recur, at);

            Mark(end);
            owner.EmitConstant(terminal.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            static bool IsMiss(Clause row, Term value) =>
                row is { Guard: null, Patterns: [var ignore], Body: Expr.Literal literal }
                && IsEffectWildcard(ignore) && value.Equals(literal.Value);

            void RestoreInput()
            {
                owner.Op(SetBinaryPosition, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
            }

            void SizeOperands(LengthHeader plan)
            {
                owner.EmitTypedRegister(
                    3,
                    IntegerTypeBits,
                    plan.Minimum,
                    plan.Maximum
                );
                owner.Operand(BeamWire.UnsignedTag, ByteMatrixWidth);
                owner.Operand(BeamWire.UnsignedTag, 0);
            }

            void MatchLength(LengthHeader plan, int compare, int onMiss)
            {
                const int ensureOperands = 3;
                const int equalityOperands = 4;
                const int skipOperands = 2;
                const int integerOperands = 6;
                int comparisons = (compare + MaximumEqualityCommandBits - 1) / MaximumEqualityCommandBits;
                EmitBitMatchHeader(
                    0,
                    onMiss,
                    ensureOperands + comparisons * equalityOperands + skipOperands + integerOperands,
                    compare + plan.Skipped + plan.LengthBits,
                    compare == 0 ? BitSyntaxDefaults.BitStringUnit : ByteMatrixWidth
                );
                EmitFixedBitEquality(compare, plan.Prefix);
                EmitBinaryPrefixSkip(plan.Skipped);
                EmitBitSegment(
                    plan.Size,
                    plan.LengthBits,
                    3,
                    XRegisterTag,
                    3
                );
                owner.Op(IsGreaterOrEqual, LabelTag, onMiss);
                owner.EmitTypedRegister(
                    3,
                    IntegerTypeBits,
                    0,
                    plan.Maximum
                );
                owner.LiteralOperand(Term.I(plan.Minimum));
            }
        }

        private sealed record PrefixField(
            BitSegment? Selector,
            BitSegment Payload,
            int Width,
            Expr.Binary? Scale,
            Integer? Factor
        );

        private bool TryEmitPrefixFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable accumulator],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Pattern.Variable padding,
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.BitwiseAnd,
                                    Left: Expr.Call { Function: AutoImportNames.BitSize, Arguments: [Expr.Variable measured] } size,
                                    Right: Expr.Literal { Value: Integer mask }
                                } align
                            },
                            Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Variable length, Pattern.Variable suffix] },
                                Value: Expr.Case { Value: Expr.Variable source, Clauses.Count: >= 2 } decision
                            },
                            Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Variable result, Pattern.Variable rest] },
                                Value: Expr.Call { Module: null, DynamicRemote: false } consume
                            },
                            Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.GreaterOrEqual,
                                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer limit }
                                    },
                                    Body: Expr.Call { Module: null, DynamicRemote: false } recur
                                },
                                {
                                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                    Body: Expr.Tuple
                                    {
                                        Items: [Expr.Call { Arguments.Count: 1 } finish, Expr.Variable returned]
                                    }
                                }
                                ]
                            }
                        ]
                        }
                    }]
                || input.Name != measured.Name || input.Name != source.Name || length.Name != tested.Name
                || mask.Value < 0 || mask.Value > MaximumBitSize || !owner.ResolvesErlangBif(size)
                || !DistinctBindings(
                    input,
                    accumulator,
                    padding,
                    length,
                    suffix,
                    result,
                    rest
                )
                || !MatchesVariables(
                    consume.Arguments,
                    length,
                    suffix,
                    accumulator
                )
                || !MatchesVariables(recur.Arguments, rest, result) || recur.Function != function.Name
                || !MatchesVariables(finish.Arguments, result) || returned.Name != rest.Name
                || !TryResolveOrdinaryCallTarget(finish, out _) || !ReturnsPrefixPair(consume)
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            var fields = new List<PrefixField>();
            foreach (var row in decision.Clauses)
            {
                if (ReadPrefixField(
                    row,
                    fields.Count,
                    decision.Clauses.Count,
                    input,
                    accumulator,
                    padding
                ) is not { } field)
                {
                    return false;
                }

                fields.Add(field);
            }

            // bit_size can raise before a frame is needed. Its successful
            // edge guarantees a matchable source for the shared skip.
            int[] alternatives = fields.Skip(1).Select(_ => Label()).ToArray();
            int joined = Label();
            int done = Label();
            int failed = Label();
            bool known = owner.HasCursorInput(function, localFunctions);
            if (known)
            {
                EmitFrameAllocation(2, 2);
                EmitFrameInitialization(0, 2);
            }

            owner.EmitCallLine(size, location);
            var at = CallLocation(size, location);
            EmitSizeInstruction(size.Function, 0, 2);
            if (known)
            {
                owner.EmitMatchContext(0);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.Operand(XRegisterTag, 2);
            if (!known)
            {
                EmitFrameAllocation(3, 2);
                EmitFrameInitialization(0, 2);
            }

            owner.EmitArithmeticLine(align.SourceLine, ref at);
            EmitCheckedArithmetic(align.Operator, 3);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.LiteralOperand(mask);
            owner.Operand(XRegisterTag, 2);
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.Op(SkipBinaryBits, LabelTag, failed);
            owner.Operand(XRegisterTag, 3);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                (long)mask.Value
            );
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BitStringUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);

            // The alternatives form a complete prefix code. A one advances
            // the cursor to the next selector. A short payload cannot match
            // another arm. Keep X0 unchanged up to the final size check.
            for (int i = 0; i < fields.Count; i++)
            {
                if (i > 0)
                {
                    Mark(alternatives[i - 1]);
                }

                var field = fields[i];
                if (field.Selector is { } selector)
                {
                    EmitBitMatchHeader(
                        3,
                        failed,
                        9,
                        1,
                        BitSyntaxDefaults.BitStringUnit
                    );
                    EmitBitSegment(
                        selector,
                        1,
                        4,
                        XRegisterTag,
                        2
                    );
                    owner.Op(ExactEqualTest, LabelTag, alternatives[i]);
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(BeamWire.IntegerTag, 0);
                }

                EmitBitMatchHeader(
                    3,
                    failed,
                    13,
                    field.Width,
                    BitSyntaxDefaults.BitStringUnit
                );
                EmitBitSegment(
                    field.Payload,
                    field.Width,
                    4,
                    XRegisterTag,
                    0
                );
                EmitByteTailOperands(4, 2, BitSyntaxDefaults.BitStringUnit);
                if (field.Scale is { } multiply)
                {
                    var previous = at;
                    owner.EmitArithmeticLine(multiply.SourceLine, ref previous);
                    EmitCheckedArithmetic(multiply.Operator, 3);
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        0,
                        (1L << field.Width) - 1
                    );
                    owner.LiteralOperand(field.Factor!);
                    owner.Operand(XRegisterTag, 0);
                }

                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 2);
                if (i < alternatives.Length)
                {
                    JumpTo(joined);
                }
            }

            Mark(joined);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(consume, at);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(
                0,
                1,
                0,
                XRegisterTag,
                YRegisterTag
            );
            owner.Op(IsGreaterOrEqual, LabelTag, done);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(limit);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, 2, 2);

            Mark(done);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(finish, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            EmitBinaryCaseFailure(decision, failed, 0);

            return true;
        }

        private bool ReturnsPrefixPair(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call) || !localFunctions.TryGetValue((call.Function, 3), out var target)
                || target.IsInlineFailure)
            {
                return false;
            }

            bool baseCase = false;
            foreach (var row in target.Clauses)
            {
                var exit = row.Body is Expr.Sequence sequence ? sequence.Items[^1] : row.Body;
                if (exit is Expr.Tuple { Items.Count: 2 })
                {
                    baseCase = true;
                }
                else if (exit is not Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } tail
                    || tail.Function != target.Name)
                {
                    return false;
                }
            }

            return baseCase;
        }

        private static PrefixField? ReadPrefixField(
            Clause row,
            int index,
            int count,
            Pattern.Variable input,
            Pattern.Variable accumulator,
            Pattern.Variable padding
        )
        {
            int depth = Math.Min(index + 1, count - 1);
            if (row is not { Guard: null, Patterns: [BitPattern { Segments: var parts }] }
                || parts.Count != depth + 3
                || parts[0] is not
                {
                    Value: Pattern.Variable { Name: VariableScopeNames.Wildcard },
                    Specification:
                    {
                        Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit,
                        Size: Expr.Variable skip, IsStringLiteral: false
                    }
                } || skip.Name != padding.Name
                || parts[^2].Value is not Pattern.Variable value || !Unsigned(parts[^2].Specification)
                || FixedSize(parts[^2].Specification) is not int width || width <= 0 || width > System.Numerics.BitOperations.Log2((ulong)MaximumBitSize) + 1
                || parts[^1] is not
                {
                    Value: Pattern.Variable tail,
                    Specification: { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BitStringUnit, Size: null }
                }
                || !DistinctBindings(
                    input,
                    accumulator,
                    padding,
                    value,
                    tail
                ))
            {
                return null;
            }

            for (int i = 0; i < depth; i++)
            {
                var part = parts[i + 1];
                if (part.Value is not Pattern.Literal { Value: Integer bit } || bit.Value != (i < index ? 1 : 0)
                    || !Unsigned(part.Specification) || FixedSize(part.Specification) != 1)
                {
                    return null;
                }
            }

            var selector = index == count - 1 ? null : parts[depth].Specification;
            if (row.Body is Expr.Tuple pair && MatchesVariables(pair.Items, value, tail))
            {
                return new PrefixField(
                    selector,
                    parts[^2].Specification,
                    width,
                    null,
                    null
                );
            }

            if (row.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable scaled,
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Multiply,
                            Left: Expr.Variable raw, Right: Expr.Literal { Value: Integer factor }
                        } multiply
                    },
                        Expr.Tuple output
                    ]
                } && raw.Name == value.Name && factor.Value > 0
                && DistinctBindings(
                    input,
                    accumulator,
                    padding,
                    value,
                    tail,
                    scaled
                )
                && MatchesVariables(output.Items, scaled, tail))
            {
                return new PrefixField(
                    selector,
                    parts[^2].Specification,
                    width,
                    multiply,
                    factor
                );
            }

            return null;

            static bool Unsigned(BitSegment segment) => segment is
            {
                Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit, Signed: false,
                Endian: BitByteOrders.Big, IsStringLiteral: false
            };
        }

        // A failed field match reports the subject of that particular
        // match. Preserve the subject itself or save its cursor position
        // before consuming any of it. A conversion only needs the tail.
        private bool TryEmitPositionedFieldPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: var body }])
            {
                return false;
            }

            if (body is Expr.Block block)
            {
                body = block.Body;
            }

            if (body is not Expr.Sequence { Items: [.., Expr.Tuple { Items: [Expr.Variable first, Expr.Variable last] }] } sequence)
            {
                return false;
            }

            var steps = sequence.Items;
            int index = steps.Count - 2;
            Expr.Call? convert = null;
            var bindings = new List<Pattern.Variable> { input };
            string expected = first.Name;
            if (index >= 0 && steps[index] is Expr.Match
                {
                    Pattern: Pattern.Variable output,
                    Value: Expr.Call { Arguments: [Expr.Variable argument] } apply
                } && output.Name == expected && TryResolveOrdinaryCallTarget(apply, out _))
            {
                convert = apply;
                expected = argument.Name;
                bindings.Add(output);
                index--;
            }

            if (index < 0 || steps[index] is not Expr.Match
                {
                    Pattern: BitPattern { Segments: [.., var field, var tail] } bits,
                    Value: Expr.Variable subject
                } match || field.Value is not Pattern.Variable value || value.Name != expected
                || tail is not
                {
                    Value: Pattern.Variable suffix,
                    Specification: { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BitStringUnit, Size: null }
                } || suffix.Name != last.Name
                || field.Specification is not
                {
                    Type: BitSegmentTypes.Binary or BitSegmentTypes.Integer, Unit: > 0,
                    IsStringLiteral: false, Signed: false, Endian: BitByteOrders.Big
                } segment)
            {
                return false;
            }

            bindings.Add(value);
            bindings.Add(suffix);
            Expr.Call? measure = null;
            Expr.Binary? alignment = null;
            Integer? mask = null;
            if (bits.Segments.Count == 3 && bits.Segments[0] is
                {
                    Value: Pattern.Variable { Name: VariableScopeNames.Wildcard },
                    Specification:
                    {
                        Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit,
                        Size: Expr.Variable skip, IsStringLiteral: false
                    }
                } && index > 0 && steps[index - 1] is Expr.Match
                {
                    Pattern: Pattern.Variable pad,
                    Value: Expr.Binary
                    {
                        Operator: ErlangOperators.BitwiseAnd,
                        Left: Expr.Call { Function: AutoImportNames.BitSize, Arguments: [Expr.Variable measured] } size,
                        Right: Expr.Literal { Value: Integer limit }
                    } operation
                } && measured.Name == subject.Name && skip.Name == pad.Name && owner.ResolvesErlangBif(size)
                && limit.Value >= 0 && limit.Value <= MaximumBitSize)
            {
                bindings.Add(pad);
                measure = size;
                alignment = operation;
                mask = limit;
                index--;
            }
            else if (bits.Segments.Count != 2)
            {
                return false;
            }

            if (index == 0 && (measure is not null || convert is not null) && subject.Name == input.Name && FixedSize(segment) is int width && width > 0
                && DistinctBindings(bindings.ToArray()))
            {
                EmitPositionedFieldPair(
                    match,
                    segment,
                    width,
                    convert,
                    measure,
                    alignment,
                    mask,
                    null
                );

                return true;
            }

            if (index != 2 || measure is null || convert is null || segment.Type != BitSegmentTypes.Binary
                || segment.Size is not Expr.Variable count || steps[0] is not Expr.Match
                {
                    Pattern: BitPattern { Segments: [var header, var rest] }, Value: Expr.Variable initial
                } prefix || initial.Name != input.Name || header.Value is not Pattern.Variable number
                || ReadCursorBitWidth(header) is not int lengthBits || rest is not
                {
                    Value: Pattern.Variable cursor,
                    Specification: { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BitStringUnit, Size: null }
                } || cursor.Name != subject.Name || steps[1] is not Expr.Match
                {
                    Pattern: Pattern.Variable length, Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable raw, Right: Expr.Literal { Value: Integer delta }
                    } addition
                } || raw.Name != number.Name || length.Name != count.Name || delta.Value <= 0
                || delta.Value > MaximumBitSize - (1L << lengthBits)
                || !DistinctBindings([.. bindings, number, cursor, length]))
            {
                return false;
            }

            EmitPositionedFieldPair(
                match,
                segment,
                lengthBits,
                convert,
                measure,
                alignment,
                mask,
                (prefix, header.Specification, addition, delta)
            );

            return true;
        }

        private void EmitPositionedFieldPair(
            Expr.Match field,
            BitSegment segment,
            int width,
            Expr.Call? convert,
            Expr.Call? measure,
            Expr.Binary? alignment,
            Integer? mask,
            (Expr.Match Match, BitSegment Header, Expr.Binary Add, Integer Delta)? prefix
        )
        {
            bool positioned = prefix.HasValue || measure is null;
            int context = positioned ? 1 : 2;
            int live = context + 1;
            int failed = Label();
            int shortPrefix = prefix.HasValue ? Label() : failed;
            int invalid = positioned ? Label() : failed;
            var at = location;
            if (positioned)
            {
                EmitBitMatchStart(context, invalid);
                SavePosition(0);
            }

            if (prefix is { } start)
            {
                EmitBitMatchHeader(
                    context,
                    shortPrefix,
                    9,
                    width,
                    BitSyntaxDefaults.BitStringUnit
                );
                EmitBitSegment(
                    start.Header,
                    width,
                    live,
                    XRegisterTag,
                    0
                );
                SavePosition(2);
                owner.EmitArithmeticLine(start.Add.SourceLine, ref at);
                EmitCheckedArithmetic(start.Add.Operator, 3);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    (1L << width) - 1
                );
                owner.LiteralOperand(start.Delta);
                owner.Operand(XRegisterTag, 0);
            }

            if (measure is not null)
            {
                int scratch = positioned ? 3 : 1;
                owner.EmitCallLine(measure, at);
                at = CallLocation(measure, at);
                EmitSizeInstruction(measure.Function, 0, scratch);
                if (positioned)
                {
                    owner.EmitMatchContext(context);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                owner.Operand(XRegisterTag, scratch);
                owner.EmitArithmeticLine(alignment!.SourceLine, ref at);
                EmitCheckedArithmetic(alignment.Operator, scratch + 1);
                owner.EmitTypedRegister(
                    scratch,
                    IntegerTypeBits,
                    0,
                    MaximumBitSize
                );
                owner.LiteralOperand(mask!);
                owner.Operand(XRegisterTag, scratch);
                if (!positioned)
                {
                    owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
                    owner.Operand(BeamWire.UnsignedTag, scratch + 1);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, context);
                }

                owner.Op(SkipBinaryBits, LabelTag, failed);
                owner.Operand(XRegisterTag, context);
                owner.EmitTypedRegister(
                    scratch,
                    IntegerTypeBits,
                    0,
                    (long)mask!.Value
                );
                owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BitStringUnit);
                owner.Operand(BeamWire.UnsignedTag, 0);
            }

            if (prefix is { } sized)
            {
                long minimum = (long)sized.Delta.Value;
                owner.Op(GetBinarySegment, LabelTag, failed);
                owner.EmitMatchContext(context);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    minimum,
                    minimum + (1L << width) - 1
                );
                owner.Operand(BeamWire.UnsignedTag, segment.Unit);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                EmitBitMatchHeader(
                    context,
                    failed,
                    convert is null ? 13 : 9,
                    checked(width * segment.Unit),
                    BitSyntaxDefaults.BitStringUnit
                );
                EmitBitSegment(
                    segment,
                    width,
                    live,
                    XRegisterTag,
                    0
                );
            }

            if (convert is null)
            {
                EmitByteTailOperands(live, 1, BitSyntaxDefaults.BitStringUnit);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitFrameAllocation(live, 1);
                EmitFrameInitialization(0, 1);
                ReadTail(YRegisterTag);
                EmitBranchCall(convert, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(failed);
            if (positioned)
            {
                RestorePosition(prefix.HasValue ? 2 : 0);
            }

            Fail(field);
            if (prefix is { } original)
            {
                Mark(shortPrefix);
                RestorePosition(0);
                Fail(original.Match);
            }

            if (positioned)
            {
                Mark(invalid);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            void SavePosition(int register)
            {
                owner.Op(GetBinaryPosition, XRegisterTag, context);
                owner.Operand(XRegisterTag, register);
                owner.Operand(BeamWire.UnsignedTag, live);
            }

            void ReadTail(int tag)
            {
                owner.Op(GetBinaryTail, XRegisterTag, context);
                owner.Operand(tag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
            }

            void RestorePosition(int register)
            {
                owner.Op(SetBinaryPosition, XRegisterTag, context);
                owner.Operand(XRegisterTag, register);
                ReadTail(XRegisterTag);
            }

            void Fail(Expr.Match match)
            {
                if (match.SourceLine > 0)
                {
                    owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
                }

                owner.Op(BadMatch, XRegisterTag, 0);
            }
        }

        private bool TryEmitCountedBinaryPrefix(FunctionDefinition function)
        {
            if (TryEmitPositionedFieldPair(function) || TryEmitPrefixFold(function))
            {
                return true;
            }

            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || function.Arity != 2 || owner.OnLoadFunction is not null
                || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [BitPattern { Segments.Count: 0 }, Pattern.Variable emptyCount],
                    Body: Expr.Variable value
                },
                {
                    Guard: null, Patterns: [BitPattern { Segments: [var stopByte, var ignoredTail] }, Pattern.Variable stopCount],
                    Body: var stop
                },
                {
                    Guard: null, Patterns: [BitPattern { Segments: [var octet, var tail] }, Pattern.Variable count],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next, _] } recur
                }
                ]
                || emptyCount.Name == VariableScopeNames.Wildcard || value.Name != emptyCount.Name
                || stopByte.Value is not Pattern.Literal { Value: Integer key }
                || !IsUnsignedByte(stopByte.Specification) || key.Value < byte.MinValue || key.Value > byte.MaxValue
                || ReadBinaryTailBinding(ignoredTail) is not { } ignored
                || ignored.Name != VariableScopeNames.Wildcard && ignored.Name == stopCount.Name
                || octet.Value is not Pattern.Variable octetBinding || !IsUnsignedByte(octet.Specification)
                || ReadBinaryTailBinding(tail) is not { } rest || rest.Name != next.Name || next.Name == VariableScopeNames.Wildcard
                || !DistinctBindings(rest, count)
                || octetBinding.Name != VariableScopeNames.Wildcard && !DistinctBindings(octetBinding, rest, count)
                || ReadScannerAdvance(
                    function,
                    recur,
                    rest.Name,
                    count.Name
                ) is not { } advance
                || advance.Right is not Expr.Literal { Value: Integer increment } || !increment.Value.IsOne
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            bool returnsCount = stop is Expr.Variable selected && selected.Name == stopCount.Name
                && selected.Name != VariableScopeNames.Wildcard;
            EntryCall? tailThrow = null;
            if (!returnsCount)
            {
                if (stop is not Expr.Call raise || ReadStackFreeThrow(raise) is not { } stackFree
                    || stackFree.Arguments.Any(argument => !AttributeLiteral.TryNormalizeConstant(argument, out _))
                    || ReadEntryCall(raise, [], allowControlTransfer: true) is not { } ordinaryThrow)
                {
                    return false;
                }

                tailThrow = PrepareStackFreeTailThrow(ordinaryThrow);
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
                {
                    if (ReferenceEquals(call, recur))
                    {
                        return true;
                    }

                    if (call.Arguments[1] is not Expr.Literal { Value: Integer seed } || !seed.Value.IsZero)
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) || !seeded || !HasBinaryLocalArgument(function, recur, trackGuardedBinaryInputs: true))
            {
                return false;
            }

            int mismatch = owner.nextLabel - 2;
            int readByte = Label();
            int continueCounting = Label();
            int restore = Label();
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetBinaryPosition, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitBitMatchHeader(
                0,
                readByte,
                2,
                0,
                tailUnit: null
            );
            EmitCount();

            Mark(readByte);
            EmitBitMatchHeader(
                0,
                restore,
                9,
                BitSyntaxDefaults.BinaryUnit,
                BitSyntaxDefaults.BitStringUnit
            );
            EmitBitSegment(
                octet.Specification,
                BitSyntaxDefaults.BinaryUnit,
                2,
                XRegisterTag,
                2
            );
            owner.Op(ExactEqualTest, LabelTag, continueCounting);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                byte.MinValue,
                byte.MaxValue
            );
            owner.LiteralOperand(key);
            if (returnsCount)
            {
                EmitCount();
            }
            else
            {
                EmitRegisterTailCall(tailThrow!);
            }

            Mark(continueCounting);
            BeamSourceLocation previous = location;
            owner.EmitArithmeticLine(advance.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2));
            owner.EmitTypedRegister(1, IntegerTypeBits, 0);
            owner.LiteralOperand(increment);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);

            Mark(restore);
            owner.Op(SetBinaryPosition, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Op(GetBinaryTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Op(Jump, LabelTag, mismatch);

            return true;

            void EmitCount()
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
