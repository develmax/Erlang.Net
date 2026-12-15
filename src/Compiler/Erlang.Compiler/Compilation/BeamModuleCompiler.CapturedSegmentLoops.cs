using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record BlockLookup(
        Expr.Call Call,
        TupleTerm Table,
        int Type,
        long Lower,
        long Upper,
        int Width
    );

    private sealed record BlockLoop(
        string Helper,
        string Finish,
        Expr.Call Measure,
        int Divisor,
        BitPattern Generator,
        BlockLookup[] Fields,
        BlockLookup Last,
        int Unit,
        int AppendLine,
        BeamSourceLocation LoopLine,
        bool CheckAlignment,
        (long Low, long High)? Offset
    );

    private readonly Dictionary<(string Name, int Arity), BlockLoop> blockLoops = [];

    private sealed partial class GeneralEmitter
    {
        // v3_core lifts the generator with a cursor and a writable accumulator.
        // beam_ssa_bsm and destructive_update also need every incoming edge
        // of the continuation, including references escaping as local funs.
        internal static (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
            ExtractBlockLoop(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation location,
                HashSet<(string Name, int Arity)> declared,
                IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> definitions
            )
        {
            var parent = (function.Name, function.Arity);
            if (compiler.ModuleOptimizationDisabled || !compiler.SsaTypeInferenceEnabled || compiler.OnLoadFunction != null
                || function.Arity is not (1 or 2) || !Closed(parent)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable arg, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: BitPattern
                            {
                                Segments: [
                                {
                                    Value: Erlang.Pattern.Variable block, Specification:
                                    {
                                        Type: BitSegmentTypes.Binary, Unit: var stride,
                                        Size: Expr.Binary
                                        {
                                            Operator: ErlangOperators.IntegerDivide,
                                            Left: Expr.Call
                                            {
                                                Function: AutoImportNames.BitSize or AutoImportNames.ByteSize,
                                                Arguments: [Expr.Variable measured]
                                            } measure,
                                            Right: Expr.Literal { Value: Integer divisor }
                                        }
                                    }
                                },
                                {
                                    Value: Erlang.Pattern.Variable rest, Specification:
                                    {
                                        Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null
                                    }
                                }
                            ]
                            },
                            Value: Expr.Variable subject
                        } split,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.BinaryComprehension
                            {
                                Body: Expr.Bits output,
                                Qualifiers: [ComprehensionQualifier.BinaryGenerator
                                {
                                    Strict: false, Source: Expr.Variable source, Pattern: var pattern
                                }]
                            }
                        } build,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable remainder, .., Expr.Variable product]
                        } finish
                    ]
                    } sequence
                } clause]
                || !compiler.ResolvesErlangBif(measure) || arg.Name != measured.Name || arg.Name != subject.Name
                || block.Name != source.Name || rest.Name != remainder.Name || result.Name != product.Name
                || stride != pattern.Segments.Count * BitSyntaxDefaults.BinaryUnit || !System.Numerics.BitOperations.IsPow2(stride)
                || divisor.Value != (measure.Function == AutoImportNames.BitSize ? stride : pattern.Segments.Count)
                || output.Segments.Count != pattern.Segments.Count
                || finish.Arguments.Count != function.Arity + 1
                || !definitions.TryGetValue((finish.Function, finish.Arguments.Count), out var consumer)
                || !Closed((consumer.Name, consumer.Arity)) || consumer.Name == function.Name
                || consumer.Clauses is not [
                {
                    Guard: null, Patterns: [BitPattern
                    {
                        Segments: [
                        var item,
                        {
                            Value: Erlang.Pattern.Variable tail, Specification:
                            {
                                Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null
                            }
                        }
                    ]
                    }, .., Erlang.Pattern.Variable acc],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable next, .., Expr.Bits
                        {
                            Segments: [
                            { Type: BitSegmentTypes.Binary, Value: Expr.Variable prefix, Size: null, Unit: var unit },
                            var final
                        ]
                        } append]
                    } recur
                } step,
                {
                    Guard: null, Patterns: [BitPattern { Segments.Count: 0 }, .., Erlang.Pattern.Variable empty],
                    Body: Expr.Variable returned
                } stop
                ]
                || recur.Function != consumer.Name || recur.Arguments.Count != consumer.Arity
                || next.Name != tail.Name || prefix.Name != acc.Name || returned.Name != empty.Name
                || IsWildcard(empty) || stop.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || !Unique(stop.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().Where(p => !IsWildcard(p))))
            {
                return null;
            }

            Erlang.Pattern.Variable? capture = null;
            Erlang.Pattern.Variable? forwarded = null;
            if (function.Arity == 2)
            {
                capture = clause.Patterns[1] as Erlang.Pattern.Variable;
                forwarded = step.Patterns[1] as Erlang.Pattern.Variable;
                if (capture is null || forwarded is null
                    || finish.Arguments[1] is not Expr.Variable sent || sent.Name != capture.Name
                    || recur.Arguments[1] is not Expr.Variable again || again.Name != forwarded.Name)
                {
                    return null;
                }
            }

            if (!Unique([arg, block, rest, result, capture]) || !Unique([tail, acc, forwarded, item.Value as Erlang.Pattern.Variable])
                || pattern.Segments.Any(s => s.Value is not Erlang.Pattern.Variable)
                || !Unique(pattern.Segments.Select(s => (Erlang.Pattern.Variable)s.Value).Append(capture))
                || ReadLookup(item, final, forwarded) is not { } last || unit < 1 || last.Width % unit != 0)
            {
                return null;
            }

            var fields = new BlockLookup[pattern.Segments.Count];
            for (int i = 0; i < fields.Length; i++)
            {
                if (ReadLookup(pattern.Segments[i], output.Segments[i], capture) is not { } field)
                {
                    return null;
                }

                fields[i] = field;
            }

            int width = fields.Sum(f => f.Width);
            if (width % BitSyntaxDefaults.BinaryUnit != 0 || width % unit != 0)
            {
                return null;
            }

            bool aligned = true;
            bool called = false;
            var offsets = new List<long>();
            foreach (var definition in definitions.Values)
            {
                foreach (var row in definition.Clauses)
                {
                    foreach (var node in LocalFunctionEntries.ClauseExpressions([row]).SelectMany(LocalFunctionEntries.Walk))
                    {
                        if (node is Expr.FunctionReference reference
                            && ((reference.Name, reference.Arity) == parent
                                || (reference.Name, reference.Arity) == (consumer.Name, consumer.Arity)))
                        {
                            return null;
                        }

                        if (node is not Expr.Call { Module: null, DynamicRemote: false } call)
                        {
                            continue;
                        }

                        var target = (call.Function, call.Arguments.Count);
                        if (target == (consumer.Name, consumer.Arity)
                            && !ReferenceEquals(call, finish) && !ReferenceEquals(call, recur))
                        {
                            return null;
                        }

                        if (target != parent)
                        {
                            continue;
                        }

                        // byte_size accepts a partial last byte. It proves matchability,
                        // but the binary suffix still needs a unit test and rollback.
                        if (call.Arguments[0] is not Expr.Variable data
                            || !row.Patterns.Any(p => p is Erlang.Pattern.Variable input && input.Name == data.Name)
                            || !ReferenceEquals(call, row.Body) && !(row.Body is Expr.Try attempt && ReferenceEquals(call, attempt.Body)))
                        {
                            return null;
                        }

                        if (row.Guard is Expr.Call { Function: AutoImportNames.IsBinary, Arguments: [Expr.Variable binary] } test
                            && compiler.ResolvesErlangBif(test) && binary.Name == data.Name)
                        {
                            called = true;
                        }
                        else if (row.Guard is Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Remainder, Left: Expr.Call
                                {
                                    Function: AutoImportNames.ByteSize, Arguments: [Expr.Variable bytes]
                                } size
                            }
                        } && compiler.ResolvesErlangBif(size) && bytes.Name == data.Name)
                        {
                            called = true;
                            aligned = false;
                        }
                        else
                        {
                            return null;
                        }

                        if (capture is not null)
                        {
                            if (call.Arguments[1] is not Expr.Literal { Value: Integer value }
                                || value.Value < int.MinValue || value.Value > int.MaxValue)
                            {
                                return null;
                            }

                            offsets.Add((long)value.Value);
                        }
                    }
                }
            }

            if (!called || !aligned && capture is not null)
            {
                return null;
            }

            string helper = GeneratedComprehensionNames.Function(
                function.Name,
                function.Arity,
                GeneratedComprehensionNames.Binary,
                0,
                WritableBinaryListHelperArity,
                0
            );
            if (!declared.Add((helper, consumer.Arity)))
            {
                return null;
            }

            var line = new BeamSourceLocation(output.PreprocessorFile ?? location.File, output.SourceLine);
            var plan = new BlockLoop(
                helper,
                consumer.Name,
                measure,
                (int)divisor.Value,
                pattern,
                fields,
                last,
                unit,
                append.SourceLine,
                line,
                !aligned,
                capture is null ? null : (offsets.Min(), offsets.Max())
            );
            compiler.blockLoops.Add(parent, plan);
            compiler.blockLoops.Add((consumer.Name, consumer.Arity), plan);
            compiler.blockLoops.Add((helper, consumer.Arity), plan);
            compiler.recursiveDefinitionOrder.Add(parent, [(helper, consumer.Arity)]);

            var arguments = new List<Expr> { source, new Expr.Bits([]) };
            var cursor = new Erlang.Pattern.Variable("$block_cursor");
            var buffer = new Erlang.Pattern.Variable("$block_buffer");
            var suffix = new BitPatternSegment(cursor, new BitSegment(
                new Expr.Variable(cursor.Name),
                null,
                BitSegmentTypes.Binary,
                BitSyntaxDefaults.BitStringUnit
            ));
            var scan = new BitPattern([.. pattern.Segments, suffix]);
            var parameters = new List<Erlang.Pattern> { scan, buffer };
            var end = new List<Erlang.Pattern> { new Erlang.Pattern.Variable(VariableScopeNames.Wildcard), buffer };
            var first = new BitSegment(
                new Expr.Variable(buffer.Name),
                null,
                BitSegmentTypes.Binary,
                BitSyntaxDefaults.BitStringUnit
            );
            var repeat = new List<Expr> { suffix.Specification.Value, output with { Segments = [first, .. output.Segments] } };
            if (capture is not null)
            {
                arguments.Add(new Expr.Variable(capture.Name));
                parameters.Add(capture);
                repeat.Add(new Expr.Variable(capture.Name));
                end.Add(new Erlang.Pattern.Variable(VariableScopeNames.Wildcard));
            }

            var lifted = new FunctionDefinition(helper, consumer.Arity, [
                new Clause(parameters, null, new Expr.Call(null, helper, repeat)),
                new Clause(end, null, first.Value)
            ]);
            var callLoop = build with { Value = new Expr.Call(null, helper, arguments) };
            var body = sequence with { Items = [split, callLoop, finish] };

            return (function with { Clauses = [clause with { Body = body }] }, [(lifted, line)]);

            bool Closed((string Name, int Arity) key) =>
                !compiler.exportedFunctions.Contains(key) && !compiler.IsDeclaredNative(key)
                && !compiler.blockLoops.ContainsKey(key);

            static bool Unique(IEnumerable<Erlang.Pattern.Variable?> names)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);

                return names.All(v => v is null || !IsWildcard(v) && seen.Add(v.Name));
            }

            BlockLookup? ReadLookup(BitPatternSegment input, BitSegment segment, Erlang.Pattern.Variable? offset)
            {
                if (input.Value is not Erlang.Pattern.Variable variable || !IsWritableIntegerSegment(input.Specification)
                    || FixedSize(input.Specification) != BitSyntaxDefaults.IntegerWidth || !IsWritableIntegerSegment(segment)
                    || FixedSize(segment) is not (> 0 and <= BeamBinaryNames.MaximumUnit)
                    || segment.Value is not Expr.Call { Function: AutoImportNames.Element, Arguments: [var index, var tuple] } lookup
                    || !compiler.ResolvesErlangBif(lookup) || !TryFoldSourceConstant(tuple, out var literal)
                    || literal is not TupleTerm table || table.Items.Any(v => v is not (Integer or Atom)))
                {
                    return null;
                }

                if (offset is not null)
                {
                    if (index is not Expr.Binary { Operator: ErlangOperators.Plus, Left: var left, Right: Expr.Variable add }
                        || add.Name != offset.Name)
                    {
                        return null;
                    }

                    index = left;
                }

                var numbers = table.Items.OfType<Integer>().Select(i => i.Value).ToArray();
                if (index is not Expr.Variable key || key.Name != variable.Name || numbers.Length == 0
                    || numbers.Min() < int.MinValue || numbers.Max() > int.MaxValue)
                {
                    return null;
                }

                int type = IntegerTypeBits | (numbers.Length == table.Items.Count ? 0 : AtomTypeBits);

                return new BlockLookup(
                    lookup,
                    table,
                    type,
                    (long)numbers.Min(),
                    (long)numbers.Max(),
                    FixedSize(segment)!.Value
                );
            }
        }

        private bool TryEmitBlockLoop(FunctionDefinition function)
        {
            var key = (function.Name, function.Arity);
            if (!owner.blockLoops.TryGetValue(key, out var plan))
            {
                return false;
            }

            if (function.Name == plan.Helper || key == (plan.Finish, plan.Offset is null ? 2 : 3))
            {
                EmitBlockIteration(
                    plan,
                    function.Name == plan.Helper,
                    function.Arity,
                    entries[key]
                );
            }
            else
            {
                EmitBlockSplit(plan, function.Arity);
            }

            return true;
        }

        private void StartBlockContext(int live, bool resume)
        {
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(resume ? ResumeMatchContext : BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
        }

        private void EmitBlockSplit(BlockLoop plan, int arity)
        {
            int failed = Label();
            int stride = plan.Fields.Length * BitSyntaxDefaults.BinaryUnit;
            int chunk = arity + (plan.CheckAlignment ? 1 : 0);
            int roots = chunk + 1;
            StartBlockContext(arity, false);
            if (plan.CheckAlignment)
            {
                EmitCursorPosition(0, arity, arity);
            }

            owner.EmitCallLine(plan.Measure, location);
            EmitSizeInstruction(plan.Measure.Function, 0, chunk);
            owner.EmitMatchContext(0);
            owner.Operand(XRegisterTag, chunk);
            EmitCheckedArithmetic(ErlangOperators.IntegerDivide, roots);
            owner.EmitTypedRegister(
                chunk,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.LiteralOperand(Term.I(plan.Divisor));
            owner.Operand(XRegisterTag, chunk);
            owner.Op(GetBinarySegment, LabelTag, failed);
            owner.EmitMatchContext(0);
            owner.Operand(BeamWire.UnsignedTag, roots);
            owner.EmitTypedRegister(
                chunk,
                IntegerTypeBits,
                0,
                MaximumBitSize / plan.Divisor
            );
            owner.Operand(BeamWire.UnsignedTag, stride);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, chunk);
            if (plan.CheckAlignment)
            {
                EmitByteAlignedTail(0, failed);
            }

            int frame = arity + 1;
            EmitFrameAllocation(roots, frame);
            SaveOutgoingX(chunk, 0);
            SaveOutgoingX(0, 1);
            if (plan.Offset is not null)
            {
                SaveOutgoingX(1, 2);
            }

            // beam_ssa_bc_size: a complete input block always contributes
            // an integral number of bytes. Only the split prefix is counted.
            owner.EmitLine(default);
            EmitSizeInstruction(AutoImportNames.BitSize, 0, roots);
            owner.EmitTypedRegister(chunk, MatchableTypeBits, unit: stride);
            owner.Operand(XRegisterTag, 0);
            owner.EmitWritableCapacityOperation(
                ErlangOperators.ShiftRight,
                System.Numerics.BitOperations.Log2((uint)stride),
                0,
                MaximumBitSize
            );
            int bytes = plan.Fields.Sum(field => field.Width) / BitSyntaxDefaults.BinaryUnit;
            if (bytes != 1)
            {
                owner.EmitWritableCapacityOperation(
                    ErlangOperators.Multiply,
                    bytes,
                    0,
                    MaximumBitSize / stride
                );
            }

            owner.instructions.WriteByte(InitializeWritableBinary);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            if (plan.Offset is not null)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    XRegisterTag,
                    2
                );
            }

            owner.MoveToX0(YRegisterTag, 0);
            EmitRangeTrim(1, arity);
            owner.EmitLine(plan.LoopLine);
            owner.EmitFieldCall(frame, entries[(plan.Helper, frame)]);
            if (plan.Offset is not null)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                arity
            );
            owner.MoveToX0(YRegisterTag, 0);
            EmitTailLocal(entries[(plan.Finish, frame)], frame, arity);

            Mark(failed);
            if (plan.CheckAlignment)
            {
                EmitCursorRestore(
                    0,
                    arity,
                    0,
                    1
                );
            }
            else
            {
                owner.Op(GetBinaryTail, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
            }

            owner.EmitLine(CallLocation(plan.Measure, location));
            owner.Op(BadMatch, XRegisterTag, 0);
        }

        private const int MatchEnsureOperands = 3;
        private const int MatchIntegerOperands = 6;

        private void EmitBlockIteration(
            BlockLoop plan,
            bool lifted,
            int arity,
            int entry
        )
        {
            BlockLookup[] fields = lifted ? plan.Fields : [plan.Last];
            int done = Label();
            int live = arity + fields.Length;
            int accumulator = lifted ? 1 : arity - 1;
            StartBlockContext(arity, !lifted);
            EmitBitMatchHeader(
                0,
                done,
                MatchEnsureOperands + fields.Length * MatchIntegerOperands,
                fields.Length * BitSyntaxDefaults.BinaryUnit,
                BitSyntaxDefaults.BitStringUnit
            );
            for (int i = 0; i < fields.Length; i++)
            {
                int register = arity + i;
                EmitBitSegment(
                    plan.Generator.Segments[i].Specification,
                    BitSyntaxDefaults.IntegerWidth,
                    register,
                    XRegisterTag,
                    register
                );
            }

            var at = location;
            for (int i = 0; i < fields.Length; i++)
            {
                var field = fields[i];
                int register = arity + i;
                owner.EmitCallLine(field.Call, at);
                at = CallLocation(field.Call, at);
                long low = byte.MinValue;
                long high = byte.MaxValue;
                if (plan.Offset is { } offset)
                {
                    EmitCheckedArithmetic(ErlangOperators.Plus, live);
                    owner.EmitTypedRegister(
                        register,
                        IntegerTypeBits,
                        low,
                        high
                    );
                    owner.EmitTypedRegister(
                        lifted ? 2 : 1,
                        IntegerTypeBits,
                        offset.Low,
                        offset.High
                    );
                    owner.Operand(XRegisterTag, register);
                    low += offset.Low;
                    high += offset.High;
                }

                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
                owner.EmitTypedRegister(
                    register,
                    IntegerTypeBits,
                    low,
                    high
                );
                owner.LiteralOperand(field.Table);
                owner.Operand(XRegisterTag, register);
            }

            owner.EmitArithmeticLine(lifted ? plan.LoopLine.Line : plan.AppendLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                live,
                fields.Sum(field => field.Width),
                accumulator,
                fields.Length + 1
            );
            // The empty writable seed has unit 256. Join with the size added
            // on every back edge, including the smaller tail iterations.
            int unit = (int)System.Numerics.BigInteger.GreatestCommonDivisor(
                MaximumSerializedTypeUnit,
                plan.Fields.Sum(field => field.Width)
            );
            if (lifted)
            {
                owner.EmitWritableBinaryAccumulator(XRegisterTag, unit);
            }
            else
            {
                owner.EmitBinarySegmentPrefix(
                    BinaryPrivateAppendSegment,
                    1,
                    plan.Unit,
                    BitByteOrders.Big
                );
                unit = (int)System.Numerics.BigInteger.GreatestCommonDivisor(unit, plan.Last.Width);
                owner.EmitTypedRegister(accumulator, MatchableTypeBits, unit: unit);
                owner.LiteralOperand(Term.A(BitSizeAtoms.All));
            }

            for (int i = 0; i < fields.Length; i++)
            {
                var field = fields[i];
                owner.EmitBinarySegmentPrefix(
                    BitSegmentTypes.Integer,
                    i + 2,
                    BitSyntaxDefaults.NumericUnit,
                    BitByteOrders.Big
                );
                owner.EmitTypedRegister(
                    arity + i,
                    field.Type,
                    field.Lower,
                    field.Upper
                );
                owner.LiteralOperand(Term.I(field.Width));
            }

            EmitTailLocal(entry, arity, null);
            Mark(done);
            owner.MoveToX0(XRegisterTag, accumulator);
            owner.instructions.WriteByte(Return);
        }

    }

    private sealed record SegmentLoops(
        Atom Read,
        Atom Write,
        Atom Key,
        Term Literal,
        BitPatternSegment Header,
        int Width,
        (Integer Width, Integer Bytes)[] Alternatives,
        Expr.Call Measure,
        Expr.Call Finish,
        string Reader,
        string Builder,
        Expr.Call Raise,
        Term[] Prefix,
        (Integer Low, Integer High) ReaderRange,
        (Integer Low, Integer High) WriterRange,
        Expr.Bits Pair,
        Expr.Call Transform,
        Expr.Call ToList,
        Expr.Call Length,
        Integer Divisor,
        Expr.Bits Product,
        BeamSourceLocation BuilderLine
    );

    private readonly Dictionary<(string Name, int Arity), SegmentLoops> segmentLoops = [];

    private sealed partial class GeneralEmitter
    {
        // v3_core emits a one-parameter binary scan and a two-parameter
        // writable loop. Lambda lifting appends the captured segment size.
        internal static (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
            ExtractSegmentLoops(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation location,
                HashSet<(string Name, int Arity)> declared
            )
        {
            if (compiler.ModuleOptimizationDisabled || !compiler.SsaTypeInferenceEnabled || compiler.OnLoadFunction != null
                || function.IsInlineFailure || compiler.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom write },
                        Erlang.Pattern.Literal { Value: Atom key }, _], Body: var literal
                },
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom read }, var scan, _],
                    Guard: Expr.GuardAlternatives { Items: var guards },
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.ListToTuple, Arguments: [
                            Expr.ListComprehension
                        {
                            Items: [Expr.Variable output], Qualifiers: [
                                ComprehensionQualifier.BinaryGenerator
                            {
                                Strict: false, Source: Expr.Variable source,
                                Pattern.Segments: [{ Value: Erlang.Pattern.Variable item, Specification: var part }]
                            } generator]
                        } list]
                    } finish
                } decode,
                {
                    Patterns: [Erlang.Pattern.Literal second, var fallback, _], Guard: { } range,
                    Body: Expr.Tuple { Items: var pair }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal third, Erlang.Pattern.Variable bad, _],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error,
                        Arguments: [Expr.Tuple { Items: [.., Expr.Variable original] } reason]
                    } raise
                },
                {
                    Patterns: [Erlang.Pattern.Literal fourth,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable bytes] }, _],
                    Guard: { } limits, Body: Expr.Bits direct
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal last, Erlang.Pattern.Variable input, _],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable values, Value: Expr.Call
                            {
                                Function: AutoImportNames.TupleToList, Arguments: [
                                Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable argument] } transform]
                            } toList
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable size, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.IntegerDivide, Left: Expr.Call
                                {
                                    Function: AutoImportNames.Length,
                                    Arguments: [Expr.Variable seq]
                                } length, Right: Expr.Literal { Value: Integer divisor }
                            }
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.BinaryComprehension
                            {
                                Body: Expr.Bits { Segments: [var segment] },
                                Qualifiers: [ComprehensionQualifier.Generator
                                {
                                    Strict: false, Pattern: Erlang.Pattern.Variable element,
                                    Source: Expr.Variable from
                                } builder]
                            }
                        },
                            Expr.Bits product]
                    } body
                } encode]
                || function.Clauses.Any(row => !IsWildcard(row.Patterns[2]))
                || CompareAtoms(read, write) >= 0 || !second.Value.Equals(read) || !third.Value.Equals(read)
                || !fourth.Value.Equals(write) || !last.Value.Equals(write) || !TryFoldSourceConstant(literal, out var seed)
                || !compiler.ResolvesErlangBif(finish) || !compiler.ResolvesErlangBif(toList)
                || !compiler.ResolvesErlangBif(length) || !compiler.ResolvesErlangBif(raise)
                || transform.Module == ErlangModuleNames.Module || IsWildcard(bad) || bad.Name != original.Name
                || reason.Items.Count < 2 || ReadConstantArguments(reason.Items.SkipLast(1)) is not { } constants
                || ReadHeader(scan) is not { } header || ReadHeader(fallback) is not { } other
                || header.Bits != other.Bits || !MatchesVariables(pair, other.Count, other.Data)
                || !DistinctBindings(header.Count, header.Data, item) || source.Name != header.Data.Name
                || item.Name != output.Name || !DynamicField(part, header.Count)
                || !DistinctBindings(prefix, bytes) || !Product(direct, prefix, bytes)
                || !BindOnce(
                    [],
                    input,
                    values,
                    size,
                    result,
                    element
                ) || input.Name != argument.Name
                || values.Name != seq.Name || from.Name != values.Name || divisor.Value <= 0
                || divisor.Value > ListLengthTypeMaximum || !DynamicField(segment, size)
                || segment.Value is not Expr.Variable stored || stored.Name != element.Name || !Product(product, size, result)
                || OpenRange(range, other.Count) is not { } decoded || OpenRange(limits, prefix) is not { } encoded
                || decoded.Low.Value + 1 >= decoded.High.Value || decoded.Low.Value < 0 || decoded.High.Value > (1L << header.Bits)
                || guards.Count != 2)
            {
                return null;
            }

            var alternatives = new List<(Integer Width, Integer Bytes)>();
            Expr.Call? measure = null;
            foreach (var guard in guards)
            {
                if (guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Literal { Value: Integer width }, Right: Expr.Variable code
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Literal { Value: Integer count }, Right: Expr.Call
                            { Function: AutoImportNames.ByteSize, Arguments: [Expr.Variable tail] } call
                        }
                    }
                    || code.Name != header.Count.Name || tail.Name != header.Data.Name || !compiler.ResolvesErlangBif(call)
                    || width.Value <= 0 || width.Value >= (1L << header.Bits) || count.Value < 0)
                {
                    return null;
                }

                measure ??= call;
                alternatives.Add((width, count));
            }

            string reader = MappingName(
                function.Name,
                function.Arity,
                0,
                1
            );
            string writer = GeneratedComprehensionNames.Function(
                function.Name,
                function.Arity,
                GeneratedComprehensionNames.Binary,
                1,
                WritableBinaryListHelperArity,
                0
            );
            if (declared.Contains((reader, 2)) || declared.Contains((writer, 3)))
            {
                return null;
            }

            var readLine = new BeamSourceLocation(
                list.PreprocessorFile ?? location.File,
                list.PreprocessorLine > 0 ? list.PreprocessorLine : list.Source?.Line ?? generator.SourceLine
            );
            var writeLine = new BeamSourceLocation(builder.GeneratorFile ?? location.File, builder.GeneratorLine);
            var plan = new SegmentLoops(
                read,
                write,
                key,
                seed,
                header.Field,
                header.Bits,
                alternatives.ToArray(),
                measure!,
                finish,
                reader,
                writer,
                raise,
                constants,
                decoded,
                encoded,
                direct,
                transform,
                toList,
                length,
                divisor,
                product,
                writeLine
            );
            var parent = (function.Name, function.Arity);
            compiler.segmentLoops.Add(parent, plan);
            compiler.segmentLoops.Add((reader, 2), plan);
            compiler.segmentLoops.Add((writer, 3), plan);
            declared.Add((reader, 2));
            declared.Add((writer, 3));
            compiler.recursiveDefinitionOrder.Add(parent, [(reader, 2), (writer, 3)]);

            var readCall = new Expr.Call(null, reader, [source, new Expr.Variable(header.Count.Name)]);
            var buildCall = new Expr.Call(null, writer, [from, new Expr.Bits([]), new Expr.Variable(size.Name)]);
            var rows = function.Clauses.ToArray();
            rows[1] = decode with
            {
                Body = finish with
                {
                    Arguments = [readCall]
                }
            };
            var steps = body.Items.ToArray();
            steps[2] = ((Expr.Match)steps[2]) with
            {
                Value = buildCall
            };
            rows[^1] = encode with
            {
                Body = body with
                {
                    Items = steps
                }
            };

            var rest = new Erlang.Pattern.Variable("$segment_tail");
            var more = new Expr.Variable(rest.Name);
            var accumulator = new Erlang.Pattern.Variable("$segment_accumulator");
            var acc = new Expr.Variable(accumulator.Name);
            var wildcard = new Erlang.Pattern.Variable(VariableScopeNames.Wildcard);
            var suffix = new BitSegment(
                more,
                null,
                BitSegmentTypes.Binary,
                BitSyntaxDefaults.BinaryUnit
            );
            var match = new BitPattern([.. generator.Pattern.Segments, new BitPatternSegment(rest, suffix)]);
            var scanNext = readCall with
            {
                Arguments = [more, readCall.Arguments[1]]
            };
            var scanLoop = new FunctionDefinition(
                reader,
                2,
                [
                new Clause([match, header.Count], null, new Expr.List([output], scanNext)),
                new Clause([wildcard, wildcard], null, new Expr.Literal(Nil.Value))]
            );
            var append = new Expr.Bits([suffix with { Value = acc }, segment]);
            var buildNext = buildCall with
            {
                Arguments = [more, append, buildCall.Arguments[2]]
            };
            var buildLoop = new FunctionDefinition(
                writer,
                3,
                [
                new Clause([new Erlang.Pattern.List([element], rest), accumulator, size], null, buildNext),
                new Clause([wildcard, accumulator, wildcard], null, acc)]
            );

            return (function with
            {
                Clauses = rows
            }, [(scanLoop, readLine), (buildLoop, writeLine)]);

            static (BitPatternSegment Field, int Bits, Erlang.Pattern.Variable Count, Erlang.Pattern.Variable Data)?
                ReadHeader(Erlang.Pattern pattern) =>
                pattern is BitPattern
                {
                    Segments: [
                    {
                        Value: Erlang.Pattern.Variable count, Specification:
                        {
                            Type: BitSegmentTypes.Integer,
                            Signed: false, Endian: BitByteOrders.Big, Unit: BitSyntaxDefaults.NumericUnit,
                            Size: Expr.Literal { Value: Integer bits }
                        }
                    } field,
                    {
                        Value: Erlang.Pattern.Variable data,
                        Specification: { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null }
                    }]
                }
                && DistinctBindings(count, data) && bits.Value > 0 && bits.Value <= BeamBinaryExtractRangeLimits.MaximumInferredSegmentBits
                && bits.Value % BitSyntaxDefaults.BinaryUnit == 0
                && (System.Numerics.BigInteger.One << (int)bits.Value) - 1 <= BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                    ? (field, (int)bits.Value, count, data) : null;

            static bool DynamicField(BitSegment field, Erlang.Pattern.Variable count) =>
                field is
                {
                    Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.BinaryUnit,
                    Endian: BitByteOrders.Big, Signed: false, Size: Expr.Variable size
                } && size.Name == count.Name;

            static bool Product(Expr.Bits bits, Erlang.Pattern.Variable count, Erlang.Pattern.Variable data) =>
                bits.Segments is [
                {
                    Type: BitSegmentTypes.Integer, Endian: BitByteOrders.Big, Unit: BitSyntaxDefaults.NumericUnit,
                    Value: Expr.Variable first, Size: Expr.Literal { Value: Integer width }
                },
                { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Value: Expr.Variable second, Size: null }]
                && width.Value > 0 && width.Value % BitSyntaxDefaults.BinaryUnit == 0
                && first.Name == count.Name && second.Name == data.Name;

            static (Integer Low, Integer High)? OpenRange(Expr guard, Erlang.Pattern.Variable field) =>
                guard is Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Literal { Value: Integer low }, Right: Expr.Variable a },
                    Right: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable b, Right: Expr.Literal { Value: Integer high } }
                }
                    && a.Name == field.Name && b.Name == field.Name && low.Value < high.Value
                    && low.Value >= BeamBinaryExtractRangeLimits.MinimumEncodedInteger && high.Value <= BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                    ? (low, high) : null;
        }

        private bool TryEmitSegmentLoops(FunctionDefinition function, int failure)
        {
            if (!owner.segmentLoops.TryGetValue((function.Name, function.Arity), out var plan))
            {
                return false;
            }

            int reader = entries[(plan.Reader, 2)];
            int builder = entries[(plan.Builder, 3)];
            long maximum = (1L << plan.Width) - 1;
            long capacity = ListLengthTypeMaximum / (long)plan.Divisor.Value;
            if ((function.Name, function.Arity) == (plan.Reader, 2))
            {
                EmitResumedIntegerScan(reader, maximum);
            }
            else if ((function.Name, function.Arity) == (plan.Builder, 3))
            {
                EmitSizedIntegerAppend(builder, capacity);
            }
            else
            {
                EmitSegmentDispatch(
                    plan,
                    failure,
                    reader,
                    builder,
                    maximum,
                    capacity
                );
            }

            return true;
        }

        private void EmitResumedIntegerScan(int entry, long upper)
        {
            int done = Label();
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(ResumeMatchContext));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetBinaryInteger, LabelTag, done);
            owner.EmitTypedRegister(0, MatchableTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                upper
            );
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitFieldCall(2, entry);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.EmitLiteralReturn(Nil.Value);
        }

        private void EmitSizedIntegerAppend(int entry, long upper)
        {
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.BeginBinaryConstruction(
                0,
                4,
                BitSyntaxDefaults.BinaryUnit,
                1,
                2
            );
            // Appending a whole number of bytes preserves the byte
            // alignment of the initial empty accumulator.
            owner.EmitWritableBinaryAccumulator(XRegisterTag, BitSyntaxDefaults.BinaryUnit);
            owner.EmitBinarySegmentPrefix(
                BitSegmentTypes.Integer,
                2,
                BitSyntaxDefaults.BinaryUnit,
                BitByteOrders.Big
            );
            owner.Operand(XRegisterTag, 3);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                upper
            );
            EmitTailLocal(entry, 3, null);
            Mark(done);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
        }

        // The context stays live until both guards have failed. byte_size
        // is total here because the prefix match established byte alignment.
        private void EmitSegmentDispatch(
            SegmentLoops plan,
            int failure,
            int reader,
            int builder,
            long maximum,
            long capacity
        )
        {
            int alternative = Label();
            int malformed = Label();
            int restore = Label();
            int accept = Label();
            int fallback = Label();
            owner.Op(StartBinaryMatch, LabelTag, alternative);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 3);
            EmitCursorPosition(3, 1, 4);
            EmitCursorExtract(
                3,
                malformed,
                plan.Header,
                plan.Width,
                4,
                4,
                BitSyntaxDefaults.BinaryUnit
            );
            owner.EmitAtomTest(0, plan.Read.Name, restore);
            var at = location;
            for (int i = 0; i < plan.Alternatives.Length; i++)
            {
                var (width, bytes) = plan.Alternatives[i];
                int first = i == 0 ? 5 : 7;
                int second = i == 0 ? 7 : 6;
                EmitTotalBinaryBif(
                    ErlangOperators.ExactEqual,
                    () => owner.EmitTypedRegister(
                        4,
                        IntegerTypeBits,
                        0,
                        maximum
                    ),
                    () => owner.LiteralOperand(width),
                    first
                );
                if (i == 0)
                {
                    owner.EmitCallLine(plan.Measure, at);
                    at = CallLocation(plan.Measure, at);
                    owner.Op(GcBifOne, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 6);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Measure.Function, 1));
                    owner.EmitTypedRegister(3, MatchableTypeBits);
                    owner.Operand(XRegisterTag, 6);
                }

                EmitTotalBinaryBif(
                    ErlangOperators.ExactEqual,
                    () => owner.EmitTypedRegister(
                        6,
                        IntegerTypeBits,
                        0,
                        ListLengthTypeMaximum
                    ),
                    () => owner.LiteralOperand(bytes),
                    second
                );
                EmitTotalBinaryBif(
                    ErlangOperators.And,
                    () => owner.EmitTypedRegister(first, AtomTypeBits),
                    () => owner.EmitTypedRegister(second, AtomTypeBits),
                    5 + i
                );
            }

            owner.EmitAtomTest(
                5,
                ErlangBooleanAtoms.False,
                accept,
                AtomTypeBits
            );
            owner.EmitAtomTest(
                6,
                ErlangBooleanAtoms.True,
                fallback,
                AtomTypeBits
            );
            Mark(accept);
            EmitFrameAllocation(5, 0);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 3);
            owner.EmitCallLine(plan.Finish, at);
            owner.EmitFieldCall(2, reader);
            EmitTerminalCallTail(
                plan.Finish,
                ErlangModuleNames.Module,
                true,
                0
            );
            Mark(fallback);
            var lower = (long)plan.ReaderRange.Low.Value + 1;
            owner.Op(IsGreaterOrEqual, LabelTag, malformed);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                maximum
            );
            owner.LiteralOperand(Term.I(lower));
            owner.Op(IsGreaterOrEqual, LabelTag, malformed);
            owner.LiteralOperand(Term.I((long)plan.ReaderRange.High.Value - 1));
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                lower,
                maximum
            );
            owner.Op(GetBinaryTail, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 5);
            EmitOwnedRecordHeap(3, 5);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(malformed);
            owner.EmitAtomTest(0, plan.Read.Name, restore);
            EmitCursorRestore(
                3,
                1,
                0,
                4
            );
            EmitScalarError(
                plan.Raise,
                plan.Prefix,
                0,
                true
            );
            Mark(restore);
            EmitCursorRestore(
                3,
                1,
                1,
                4
            );
            EmitWriter();

            Mark(alternative);
            int simple = Label();
            int other = Label();
            int error = Label();
            int pair = Label();
            int build = Label();
            owner.EmitAtomTest(1, plan.Key.Name, other);
            owner.EmitMembershipSelect(0, pair, [(plan.Read, error), (plan.Write, simple)]);
            Mark(simple);
            owner.EmitLiteralReturn(plan.Literal);
            Mark(other);
            owner.EmitAtomTest(0, plan.Read.Name, pair);
            Mark(error);
            EmitScalarError(
                plan.Raise,
                plan.Prefix,
                1,
                true
            );
            Mark(pair);
            EmitTupleArityGuard(1, 2, build);
            owner.EmitAtomTest(0, plan.Write.Name, failure);
            owner.EmitTuplePart(1, 0, 3);
            owner.Op(IsLess, LabelTag, build);
            owner.LiteralOperand(plan.WriterRange.Low);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsLess, LabelTag, build);
            owner.EmitTypedRegister(3, AnyTypeBits, lower: (long)plan.WriterRange.Low.Value);
            owner.LiteralOperand(plan.WriterRange.High);
            owner.EmitTuplePart(1, 1, 0);
            EmitPrefix(
                plan.Pair,
                4,
                () => owner.EmitTypedRegister(
                    3,
                    NumberTypeBits,
                    (long)plan.WriterRange.Low.Value,
                    (long)plan.WriterRange.High.Value
                ),
                () => owner.Operand(XRegisterTag, 0)
            );
            owner.instructions.WriteByte(Return);
            Mark(build);
            EmitWriter();

            void EmitWriter()
            {
                owner.EmitAtomTest(0, plan.Write.Name, failure);
                EmitGeneralFrame(2, 0, 2);
                owner.MoveToX0(XRegisterTag, 1);
                var previous = EmitBranchCall(plan.Transform, location);
                previous = EmitBranchCall(plan.ToList with
                {
                    Module = ErlangModuleNames.Module
                }, previous);
                owner.EmitCallLine(plan.Length, previous);
                owner.Op(GcBifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Length.Function, 1));
                owner.EmitTypedRegister(0, ProperListTypeBits);
                owner.Operand(XRegisterTag, 1);
                EmitCheckedArithmetic(ErlangOperators.IntegerDivide, 2);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum
                );
                owner.LiteralOperand(plan.Divisor);
                owner.Operand(YRegisterTag, 1);
                owner.EmitLine(default);
                EmitCheckedArithmetic(ErlangOperators.Multiply, 2);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum
                );
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    capacity,
                    YRegisterTag
                );
                owner.Operand(XRegisterTag, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(InitializeWritableBinary);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                owner.EmitLine(plan.BuilderLine);
                owner.EmitFieldCall(3, builder);
                EmitPrefix(
                    plan.Product,
                    1,
                    () => owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        0,
                        capacity,
                        YRegisterTag
                    ),
                    () => owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit)
                );
                owner.EmitFrameReturn(1);
            }

            void EmitPrefix(
                Expr.Bits bits,
                int live,
                Action header,
                Action tail
            )
            {
                var prior = location;
                owner.EmitArithmeticLine(bits.SourceLine, ref prior);
                owner.BeginBinaryConstruction(
                    0,
                    live,
                    BitSyntaxDefaults.BinaryUnit,
                    0,
                    2
                );
                var field = bits.Segments[0];
                owner.EmitBinarySegmentPrefix(
                    field.Type,
                    1,
                    field.Unit,
                    field.Endian
                );
                header();
                owner.LiteralOperand(((Expr.Literal)field.Size!).Value);
                owner.EmitBinarySegmentPrefix(
                    BitSegmentTypes.Binary,
                    2,
                    BitSyntaxDefaults.BinaryUnit,
                    BitByteOrders.Big
                );
                tail();
                owner.LiteralOperand(Term.A(BitSizeAtoms.All));
            }
        }
    }
}
