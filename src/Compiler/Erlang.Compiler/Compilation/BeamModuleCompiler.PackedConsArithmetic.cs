using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSourceRanges(FunctionDefinition function, int failure)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || owner.OnLoadFunction is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitFormattedRows(function, failure)
                || TryEmitStrictPairMapper(function)
                || TryEmitPairTraversal(function, failure)
                || TryEmitIntervalDispatch(function, failure)
                || TryEmitRangeWindow(function)
                || TryEmitRangeCollection(function)
                || TryEmitDelimiterLoop(function, failure)
                || TryEmitCounterDispatch(function)
                || TryEmitCounterList(function)
                || TryEmitDecodedListResult(function) || TryEmitPaddedPair(function) || TryEmitFormattedPair(function);
        }

        private bool TryEmitDecodedListResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y] } call,
                        Clauses: [{ Guard: Expr.Call guard, Patterns: [Pattern.Variable value], Body: Expr.Variable same }, _, _, ..]
                    } decision
                }]
                || !DistinctBindings(a, b, value) || a.Name != x.Name || b.Name != y.Name || value.Name != same.Name
                || !IsListGuard(guard, value.Name) || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            var tags = new HashSet<Atom>();
            foreach (var clause in decision.Clauses.Skip(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                    Pattern.Literal { Value: Atom tag }, Pattern.Variable payload, Pattern.Variable rest]
                        }], Body: Expr.Variable result
                    }
                    || !tags.Add(tag) || !DistinctBindings(a, b, payload)
                    || !IsWildcard(rest) && !DistinctBindings(
                        a,
                        b,
                        payload,
                        rest
                    ) || result.Name != payload.Name)
                {
                    return false;
                }
            }

            int pair = Label();
            int common = Label();
            int bad = Label();
            EmitFrameAllocation(2, 0);
            EmitBranchCall(call, location);
            owner.Op(IsList, LabelTag, pair);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();
            Mark(pair);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                3,
                bad
            );
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, bad, tags.OrderBy(atom => atom, Comparer<Atom>.Create(CompareAtoms)).Select(tag => (tag, common)));
            Mark(common);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn();
            EmitBooleanCaseFailure(bad, CaseSourceLocation(decision));

            return true;
        }

        private void EmitUnaryGc(string operation, int live)
        {
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation, 1));
        }

        private bool TryEmitPaddedPair(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match
                        {
                            Pattern: Pattern.Variable digits, Value: Expr.Call
                            {
                                Function: AutoImportNames.IntegerToList,
                                Arguments: [Expr.Call { Function: AutoImportNames.Abs, Arguments: [Expr.Variable original] } abs]
                            } convert
                        },
                Expr.Match
                        {
                            Pattern: Pattern.Variable width, Value: Expr.Call
                            {
                                Function: AutoImportNames.Max, Arguments: [
                    Expr.Literal minimum, Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable text] } length]
                            } max
                        },
                Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable value, Right: Expr.Literal threshold },
                                Body: Expr.Tuple { Items: [Expr.Literal replacement, Expr.Variable shortWidth] }
                            },
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: Expr.Tuple { Items: [Expr.Variable actual, Expr.Variable fullWidth] }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(input, digits, width) || input.Name != original.Name || text.Name != digits.Name
                || value.Name != input.Name || shortWidth.Name != width.Name || actual.Name != digits.Name || fullWidth.Name != width.Name
                || !owner.ResolvesErlangBif(abs) || !owner.ResolvesErlangBif(convert) || !owner.ResolvesErlangBif(max)
                || !owner.ResolvesErlangBif(length))
            {
                return false;
            }

            int full = Label();
            owner.EmitCallLine(abs, location);
            EmitUnaryGc(abs.Function, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(convert, CallLocation(abs, location));
            owner.EmitCallLine(length, at);
            EmitUnaryGc(length.Function, 1);
            owner.EmitTypedRegister(0, ConsTypeBits);
            owner.Operand(XRegisterTag, 1);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, max.Function, 2));
            owner.LiteralOperand(minimum.Value);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                1,
                ListLengthTypeMaximum
            );
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsLess, LabelTag, full);
            owner.EmitTypedRegister(0, NumberTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(threshold.Value);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(replacement.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(1);
            Mark(full);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitFormattedPair(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable payload],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable text, Pattern.Variable width] },
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg] } make
                        },
                    Expr.List
                        {
                            Tail: null, Items: [Expr.Literal prefix, Expr.Call
                            {
                                Arguments: [
                        Expr.Literal format, Expr.List { Tail: null, Items: [Expr.Variable w, Expr.Variable t] }]
                            } call,
                        Expr.Variable value, Expr.Literal suffix]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    payload,
                    text,
                    width
                ) || input.Name != arg.Name || payload.Name != value.Name
                || w.Name != width.Name || t.Name != text.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || owner.IsDeclaredNative((make.Function, 1)) || !localFunctions.TryGetValue((make.Function, 1), out var callee)
                || callee.Clauses.Any(row => !ReturnsPair(row.Body)))
            {
                return false;
            }

            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(make, location);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(format.Value, 0);
            EmitBranchCall(call, at);
            EmitOwnedRecordHeap(6, 1);
            owner.Op(PutList, YRegisterTag, 0);
            owner.LiteralOperand(Term.List(suffix.Value));
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitBranchCons(() => owner.LiteralOperand(prefix.Value), 0, 0);
            owner.EmitFrameReturn(1);

            return true;

            static bool ReturnsPair(Expr e) => e switch
            {
                Expr.Tuple { Items.Count: 2 } => true,
                Expr.If decision => decision.Clauses.All(c => ReturnsPair(c.Body)),
                Expr.Case decision => decision.Clauses.All(c => ReturnsPair(c.Body)),
                Expr.Sequence sequence => ReturnsPair(sequence.Items[^1]),
                _ => false
            };
        }

        // Keep the argument live in X0 until the last projection. As in
        // beam_ssa_type, a bound on a local argument must hold at every call.
        private bool HasOnlySizeInputs(FunctionDefinition target)
        {
            var key = (target.Name, target.Arity);
            if (owner.OnLoadFunction is not null || owner.exportedFunctions.Contains(key) || owner.IsDeclaredNative(key))
            {
                return false;
            }

            var proven = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var calls = new List<Expr.Call>();
            bool reached = false;
            foreach (var node in localFunctions.Values.SelectMany(f => LocalFunctionEntries.ClauseExpressions(f.Clauses))
                .SelectMany(LocalFunctionEntries.Walk))
            {
                if (node is Expr.FunctionReference reference && (reference.Name, reference.Arity) == key)
                {
                    return false;
                }

                if (node is Expr.Call { Module: null, DynamicRemote: false, Arguments: [var argument] } call && call.Function == target.Name)
                {
                    reached = true;
                    if (!IsSize(argument))
                    {
                        calls.Add(call);
                    }
                }

                if (node is not Expr.Sequence sequence)
                {
                    continue;
                }

                var sizes = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in sequence.Items)
                {
                    var value = item is Expr.Match match ? match.Value : item;
                    if (value is Expr.Call { Arguments: [Expr.Variable size] } use && sizes.Contains(size.Name))
                    {
                        proven.Add(use);
                    }

                    if (item is Expr.Match { Pattern: Pattern.Variable variable } && IsSize(value)
                        && variable.Name != VariableScopeNames.Wildcard)
                    {
                        sizes.Add(variable.Name);
                    }
                }
            }

            return reached && calls.All(proven.Contains);

            bool IsSize(Expr expression) => expression is Expr.Call
            {
                DynamicRemote: false, Function: AutoImportNames.ByteSize or AutoImportNames.BitSize, Arguments.Count: 1
            } size && (size.Module == ErlangModuleNames.Module
                || size.Module is null && owner.ResolvesErlangBif(size) && !entries.ContainsKey((size.Function, 1)));
        }

        private bool TryEmitMaskedList(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.List
                    {
                        Tail: null, Items: [
                        Expr.Binary { Operator: ErlangOperators.ShiftRight, Left: Expr.Binary first, Right: Expr.Literal { Value: Integer shift } } shifted,
                        Expr.Binary second]
                    }
                }] || input.Name == VariableScopeNames.Wildcard || !Mask(first, out long high) || !Mask(second, out long low)
                || shift.Value < 0 || shift.Value > OtpSizeUpperBound)
            {
                return false;
            }

            bool bounded = HasOnlySizeInputs(function);
            var previous = location;
            Project(
                first,
                0,
                high,
                1,
                1
            );
            Project(
                shifted,
                1,
                (long)shift.Value,
                1,
                2
            );
            Project(
                second,
                0,
                low,
                0,
                2
            );
            EmitOwnedRecordHeap(4, 2);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;

            bool Mask(Expr.Binary op, out long value)
            {
                value = 0;
                if (op is not { Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable variable, Right: Expr.Literal { Value: Integer mask } }
                    || variable.Name != input.Name || mask.Value < 0 || mask.Value > OtpSizeUpperBound)
                {
                    return false;
                }

                value = (long)mask.Value;

                return true;
            }

            void Project(
                Expr.Binary op,
                int source,
                long literal,
                int destination,
                int live
            )
            {
                owner.EmitArithmeticLine(op.SourceLine, ref previous);
                EmitCheckedArithmetic(op.Operator, live);
                if (source != 0 || bounded)
                {
                    owner.EmitTypedRegister(
                        source,
                        IntegerTypeBits,
                        0,
                        source == 0 ? OtpSizeUpperBound : high
                    );
                }
                else
                {
                    owner.Operand(XRegisterTag, source);
                }
                owner.Operand(BeamWire.IntegerTag, literal);
                owner.Operand(XRegisterTag, destination);
            }
        }

        private void EmitCheckedArithmetic(string operation, int live, int failure = 0)
        {
            owner.Op(GcBifTwo, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation, 2));
        }

        private bool TryEmitPackedConsArithmetic(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || function.Arity is not (1 or 3) || function.Clauses.Count != (function.Arity == 1 ? 2 : 3)
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: var items, Tail: Pattern.Variable tail }, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable packed, Value: var expression },
                            Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable rest, Expr.List { Items: var incremented, Tail: null }, var count]
                        } recur
                        ]
                    }
                } head
                || items.Count != BitSyntaxDefaults.BinaryUnit || items.Any(item => item is not Pattern.Variable { })
                || !DistinctBindings([.. items.Cast<Pattern.Variable>(), tail, packed]) || rest.Name != tail.Name
                || !entries.TryGetValue((recur.Function, 3), out int recursiveEntry))
            {
                return false;
            }

            bool hasAccumulator = function.Arity == 3;
            if (hasAccumulator && recur.Function != function.Name)
            {
                return false;
            }

            var stages = new List<(Expr.Binary? Shift, Expr.Binary? Combine)>();
            if (!ReadPack(expression, items.Count - 1) || stages.Count != items.Count)
            {
                return false;
            }

            if (function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Pattern.Variable residual, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable unused, Pattern.Variable lastByte] },
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [
                                        Expr.Variable buffer, Expr.Literal { Value: Integer shift },
                                        Expr.Literal { Value: Integer seed }
                                    ]
                            } remainder
                        },
                            Expr.Tuple { Items: [var total, Expr.Variable sentUnused, Expr.List bytes] }
                        ]
                    }
                } fallback
                || !DistinctBindings(residual, unused, lastByte) || buffer.Name != residual.Name
                || sentUnused.Name != unused.Name || bytes.Tail is not null
                || !EntriesForTail(remainder, out int remainderEntry)
                || !ReturnsTuple(
                    remainder,
                    2,
                    [],
                    exact: true
                ))
            {
                return false;
            }

            Expr.Binary? mainCount = null;
            Expr.Binary? fallbackCount = null;
            if (hasAccumulator)
            {
                if (head.Patterns is not [_, Pattern.Variable acc, Pattern.Variable size]
                    || fallback.Patterns is not [_, Pattern.Variable saved, Pattern.Variable oldCount]
                    || !DistinctBindings([.. items.Cast<Pattern.Variable>(), tail, packed, acc, size])
                    || !DistinctBindings(
                        residual,
                        unused,
                        lastByte,
                        saved,
                        oldCount
                    )
                    || incremented is not [Expr.Variable carry, Expr.Variable number] || carry.Name != acc.Name || number.Name != packed.Name
                    || ReadIncrement(count, size.Name) is not { } step || ReadIncrement(total, oldCount.Name) is not { } extra
                    || bytes.Items is not [Expr.Variable current, Expr.Variable octet] || current.Name != saved.Name || octet.Name != lastByte.Name
                    || function.Clauses[1] is not
                    {
                        Guard: null,
                        Patterns: [
                            Pattern.List { Items.Count: 0, Tail: null } or Pattern.Literal { Value: Nil },
                            Pattern.Variable finalList,
                            Pattern.Variable finalLength
                        ],
                        Body: Expr.Tuple
                        {
                            Items: [
                                Expr.Variable resultLength, Expr.Literal { Value: Integer zero }, Expr.Variable resultBytes
                            ]
                        }
                    }
                    || !DistinctBindings(finalList, finalLength) || !zero.Value.IsZero
                    || resultLength.Name != finalLength.Name || resultBytes.Name != finalList.Name)
                {
                    return false;
                }

                mainCount = step;
                fallbackCount = extra;
            }
            else if (incremented is not [Expr.Variable number] || number.Name != packed.Name
                || count is not Expr.Literal { Value: Integer firstCount } || !firstCount.Value.IsOne
                || total is not Expr.Literal { Value: Integer initial } || !initial.Value.IsOne
                || bytes.Items is not [Expr.Variable octet] || octet.Name != lastByte.Name)
            {
                return false;
            }

            var typeFacts = ReadLocalArgumentFacts(function, listArithmetic: true);
            if ((typeFacts?[0] & PairFacts.BitList) != PairFacts.BitList
                || hasAccumulator && (typeFacts?[2] & PairFacts.Positive) != PairFacts.Positive)
            {
                return false;
            }

            int fallbackLabel = Label();
            int empty = hasAccumulator ? Label() : fallbackLabel;
            int first = function.Arity;
            int list = first + 1;
            int temporary = first + 2;
            int fullLive = function.Arity + items.Count;
            for (int index = 0; index < items.Count; index++)
            {
                int source = index == 0 ? 0 : list;
                int output = index == 0 ? first : index == items.Count - 1 ? 0 : list + index;
                owner.Op(IsNonemptyList, LabelTag, index == 0 ? empty : fallbackLabel);
                owner.Operand(XRegisterTag, source);
                owner.Op(GetList, XRegisterTag, source);
                owner.Operand(XRegisterTag, output);
                owner.Operand(XRegisterTag, list);
            }

            var previous = location;
            long maxPacked = 0;
            for (int index = 0; index < stages.Count; index++)
            {
                var (shiftOperation, combine) = stages[index];
                bool last = index == stages.Count - 1;
                int source = index == 0 ? first : last ? 0 : list + index;
                int destination = index == 0 ? first : last ? 0 : temporary;
                long contribution = 1L << (stages.Count - index - 1);
                if (shiftOperation is not null)
                {
                    Arithmetic(shiftOperation, fullLive);
                    owner.EmitTypedRegister(
                        source,
                        IntegerTypeBits,
                        0,
                        1
                    );
                    owner.LiteralOperand(((Expr.Literal)shiftOperation.Right).Value);
                    owner.Operand(XRegisterTag, destination);
                }

                if (combine is not null)
                {
                    int live = last ? list + 1 : index == stages.Count - 2 ? temporary + 1 : fullLive;
                    int result = last ? 0 : first;
                    Arithmetic(combine, live);
                    owner.EmitTypedRegister(
                        first,
                        IntegerTypeBits,
                        0,
                        maxPacked
                    );
                    owner.EmitTypedRegister(
                        destination,
                        IntegerTypeBits,
                        0,
                        contribution
                    );
                    owner.Operand(XRegisterTag, result);
                }

                maxPacked += contribution;
            }

            if (mainCount is not null)
            {
                Arithmetic(mainCount, list + 1);
                owner.EmitTypedRegister(2, IntegerTypeBits, lower: 1);
                owner.Operand(BeamWire.IntegerTag, 1);
                owner.Operand(XRegisterTag, 2);
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, hasAccumulator ? 4 : 2);
            owner.Operand(BeamWire.UnsignedTag, list + 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, hasAccumulator ? 0 : 1);
            if (hasAccumulator)
            {
                owner.Op(PutList, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }
            owner.MoveToX0(XRegisterTag, list);
            if (!hasAccumulator)
            {
                owner.EmitConstant(((Expr.Literal)count).Value, 2);
            }

            EmitTailLocal(recursiveEntry, 3, frame: null);

            Mark(fallbackLabel);
            EmitFrameAllocation(function.Arity, hasAccumulator ? 2 : 0);
            if (hasAccumulator)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    YRegisterTag,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    1
                );
            }

            owner.EmitConstant(seed, 2);
            owner.EmitConstant(shift, 1);
            owner.EmitCallLine(remainder, location);
            owner.EmitFieldCall(3, remainderEntry);
            if (fallbackCount is not null)
            {
                previous = CallLocation(remainder, location);
                Arithmetic(fallbackCount, 1);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    lower: 1,
                    registerTag: YRegisterTag
                );
                owner.Operand(BeamWire.IntegerTag, 1);
                owner.Operand(XRegisterTag, 1);
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, hasAccumulator ? 8 : 6);
            owner.Operand(BeamWire.UnsignedTag, hasAccumulator ? 2 : 1);
            int unusedRegister = hasAccumulator ? 2 : 1;
            owner.EmitTuplePart(0, 0, unusedRegister);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, 0);
            if (hasAccumulator)
            {
                owner.Op(PutList, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 3);
            if (hasAccumulator)
            {
                owner.Operand(XRegisterTag, 1);
            }
            else
            {
                owner.LiteralOperand(((Expr.Literal)total).Value);
            }

            owner.Operand(XRegisterTag, unusedRegister);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(hasAccumulator ? 2 : 0);
            if (hasAccumulator)
            {
                Mark(empty);
                owner.Op(TestHeap, BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(BeamWire.IntegerTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }

            return true;

            bool ReadPack(Expr piece, int index)
            {
                Expr.Binary? combined = null;
                if (index != 0)
                {
                    if (piece is not Expr.Binary { Operator: ErlangOperators.BitwiseOr } join || !ReadPack(join.Left, index - 1))
                    {
                        return false;
                    }

                    combined = join;
                    piece = join.Right;
                }

                int amount = items.Count - index - 1;
                Expr.Binary? shiftExpression = null;
                if (amount > 0)
                {
                    if (piece is not Expr.Binary
                        {
                            Operator: ErlangOperators.ShiftLeft, Right: Expr.Literal { Value: Integer shiftCount }
                        } bits || shiftCount.Value != amount)
                    {
                        return false;
                    }

                    shiftExpression = bits;
                    piece = bits.Left;
                }

                if (piece is not Expr.Variable bit || ((Pattern.Variable)items[index]).Name != bit.Name)
                {
                    return false;
                }

                stages.Add((shiftExpression, combined));

                return true;
            }

            bool EntriesForTail(Expr.Call call, out int entry) => entries.TryGetValue((call.Function, 3), out entry);

            static Expr.Binary? ReadIncrement(Expr value, string input) => value is Expr.Binary
            {
                Operator: ErlangOperators.Plus,
                Left: Expr.Variable source,
                Right: Expr.Literal { Value: Integer increment }
            } sum && source.Name == input && increment.Value.IsOne ? sum : null;

            void Arithmetic(Expr.Binary operation, int live)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
            }
        }
    }
}
