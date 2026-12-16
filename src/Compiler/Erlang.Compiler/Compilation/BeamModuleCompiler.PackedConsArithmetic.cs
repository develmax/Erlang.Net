using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairedRangeCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable source, Pattern.Variable count, Pattern.Variable limit],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable first,
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Tuple { Items: [Expr.Variable a, Expr.Literal saltA] }, Expr.Variable rangeA]
                                } left
                            },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable second,
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Tuple { Items: [Expr.Variable b, Expr.Literal saltB] }, Expr.Variable rangeB]
                                } right
                            },
                                Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable x, Expr.Variable y, Expr.Variable n, Expr.Variable m, var initial]
                            } tail]
                        }
                    }]
                || !DistinctBindings(
                    source,
                    count,
                    limit,
                    first,
                    second
                )
                || a.Name != source.Name || b.Name != source.Name || rangeA.Name != limit.Name || rangeB.Name != limit.Name
                || x.Name != first.Name || y.Name != second.Name || n.Name != count.Name || m.Name != limit.Name
                || ReadArithmeticCallRange(left) is null || ReadArithmeticCallRange(right) is null
                || !AttributeLiteral.TryNormalizeConstant(initial, out Term seed)
                || !entries.TryGetValue((tail.Function, tail.Arguments.Count), out int entry))
            {
                return false;
            }

            int arity = function.Arity;
            int savedSource = arity - 1;
            EmitFrameAllocation(arity, arity, 3);
            for (int slot = 0; slot < arity; slot++)
            {
                SaveOutgoingX(arity - slot - 1, slot);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(saltA.Value);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(left, location);

            // The first result is live in X0 until the last read of the original input, then reuses its slot.
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, savedSource);
            owner.LiteralOperand(saltB.Value);
            SaveOutgoingX(0, savedSource);
            ReloadOutgoingY(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitBranchCall(right, at);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(seed, 4);
            ReloadOutgoingY(savedSource, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, tail.Arguments.Count, entry), tail.Arguments.Count, arity);

            return true;
        }

        private (long? Lower, long? Upper)? ReadForwardedIntegerRange(FunctionDefinition function, Expr.Call recur, int index)
        {
            var signature = (function.Name, function.Arity);
            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || sites.Indirect.Contains(signature) || !sites.Direct.TryGetValue(signature, out var callers))
            {
                return null;
            }

            (long? Lower, long? Upper)? result = null;
            foreach (var site in callers)
            {
                // The caller verifies that the back edge passes this parameter unchanged.
                if (ReferenceEquals(site.Call, recur))
                {
                    continue;
                }

                if (site.InNestedScope)
                {
                    return null;
                }

                Expr operand = site.Call.Arguments[index];
                if (operand is Expr.Variable variable)
                {
                    if (FindPriorAtomBinding(site, variable.Name) is not { } binding)
                    {
                        return null;
                    }

                    operand = binding;
                }

                if (ReadArithmeticCallRange(operand) is not { } known)
                {
                    return null;
                }

                if (result is not { } previous)
                {
                    result = known;
                    continue;
                }

                result = (
                    previous.Lower is long lo && known.Lower is long lower ? Math.Min(lo, lower) : null,
                    previous.Upper is long hi && known.Upper is long upper ? Math.Max(hi, upper) : null);
            }

            return result;
        }

        private bool TryEmitArithmeticConsRecursion(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 3 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null, Body: Expr.Variable returned } stop,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Binary expression },
                                Expr.Call { Module: null, DynamicRemote: false } recur]
                    }
                } loop]
                || !HasUnconditionalParameters(loop) || recur.Function != function.Name || recur.Arguments.Count != function.Arity
                || stop.Patterns[^1] is not Pattern.Variable accumulator || !DistinctBindings(accumulator)
                || returned.Name != accumulator.Name
                || recur.Arguments[^1] is not Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail }
                || head.Name != value.Name)
            {
                return false;
            }

            int arity = function.Arity;
            int list = arity - 1;
            var inputs = loop.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, value]) || tail.Name != inputs[list].Name)
            {
                return false;
            }

            int counter = -1;
            for (int index = 0; index < list; index++)
            {
                if (stop.Patterns[index] is Pattern.Literal { Value: Integer } && counter < 0)
                {
                    counter = index;
                }
                else if (!IsWildcard(stop.Patterns[index]) || recur.Arguments[index] is not Expr.Variable forwarded
                    || forwarded.Name != inputs[index].Name)
                {
                    return false;
                }
            }

            if (counter < 0 || stop.Patterns[counter] is not Pattern.Literal end
                || recur.Arguments[counter] is not Expr.Binary
                {
                    Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                    Left: Expr.Variable current, Right: Expr.Literal { Value: Integer delta }
                } step || current.Name != inputs[counter].Name)
            {
                return false;
            }

            // A linear arithmetic expression with a shared counter step needs only one temporary.
            // Stop before emission if there is any other read of the old counter or a second computed operand.
            var uses = new Stack<(Expr.Binary Operation, int Register, bool Left)>();
            var node = expression;
            while (node.Operator is ErlangOperators.Multiply or ErlangOperators.Plus or ErlangOperators.Minus
                or ErlangOperators.Remainder or ErlangOperators.IntegerDivide)
            {
                bool left = node.Left is Expr.Binary;
                if ((left ? node.Left : node.Right) is not Expr.Binary child
                    || (left ? node.Right : node.Left) is not Expr.Variable operand)
                {
                    break;
                }

                int reg = FindAtomParameter(loop.Patterns, operand.Name);
                if (reg < 0 || reg == counter || reg == list)
                {
                    return false;
                }

                uses.Push((node, reg, left));
                node = child;
            }

            if (uses.Count == 0 || node.Operator != step.Operator || node.Left is not Expr.Variable source
                || source.Name != current.Name || node.Right is not Expr.Literal constant || !delta.Equals(constant.Value))
            {
                return false;
            }

            var ranges = uses.Select(use => use.Register).Distinct()
                .ToDictionary(register => register, register => ReadForwardedIntegerRange(function, recur, register));
            if (!ranges.Values.Any(range => range.HasValue))
            {
                return false;
            }

            int again = Label();
            owner.Op(ExactEqualTest, LabelTag, again);
            owner.Operand(XRegisterTag, counter);
            owner.LiteralOperand(end.Value);
            owner.MoveToX0(XRegisterTag, list);
            owner.instructions.WriteByte(Return);
            Mark(again);
            var at = location;
            owner.EmitArithmeticLine(node.SourceLine, ref at);
            EmitCheckedArithmetic(node.Operator, arity);
            owner.Operand(XRegisterTag, counter);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, counter);

            int prior = counter;
            int type = NumberTypeBits;
            foreach (var use in uses)
            {
                owner.EmitArithmeticLine(use.Operation.SourceLine, ref at);
                EmitCheckedArithmetic(use.Operation.Operator, prior == counter ? arity : arity + 1);
                if (use.Left)
                {
                    owner.EmitTypedRegister(prior, type);
                }

                if (ranges[use.Register] is { } range)
                {
                    owner.EmitTypedRegister(
                        use.Register,
                        IntegerTypeBits,
                        range.Lower,
                        range.Upper
                    );
                }
                else
                {
                    owner.Operand(XRegisterTag, use.Register);
                }

                if (!use.Left)
                {
                    owner.EmitTypedRegister(prior, type);
                }

                prior = arity;
                type = use.Operation.Operator is ErlangOperators.Remainder or ErlangOperators.IntegerDivide
                    ? IntegerTypeBits : NumberTypeBits;
                owner.Operand(XRegisterTag, prior);
            }

            EmitOwnedRecordHeap(2, arity + 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, prior), list, list);
            EmitPreparedTail(recur, at);

            return true;
        }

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

        // Preserve clause priority when adjacent cons rows do not have
        // the same first discriminator. The unguarded prefix keeps the
        // list in X1 for the later boolean partition. Singleton failures
        // in either partition share a projection of the original head.
        private bool TryEmitPartitionedConsRows(FunctionDefinition function, int failure)
        {
            var rows = function.Clauses;
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 5
                || rows.Count < 10 || rows.Any(row => row.Guard is not null)
                || rows[0].Patterns is not [Erlang.Pattern.Variable, var nil, Erlang.Pattern.Literal { Value: Integer count },
                    Erlang.Pattern.Literal { Value: Integer remaining }, Erlang.Pattern.Variable]
                || rows[1].Patterns is not [Erlang.Pattern.Variable, var empty, Erlang.Pattern.Literal { Value: Integer stop },
                    Erlang.Pattern.Variable, Erlang.Pattern.Variable]
                || rows[2].Patterns is not [Erlang.Pattern.Variable, Erlang.Pattern.Variable, Erlang.Pattern.Variable,
                    Erlang.Pattern.Literal { Value: Integer boundary }, Erlang.Pattern.Variable]
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(empty) || !stop.Equals(count)
                || !remaining.Equals(boundary) || ReturnPlan(rows[0]) is not { } done
                || ReturnPlan(rows[1]) is not { } emitPartial || ReturnPlan(rows[2]) is not { } full
                || rows[^1] is not
                {
                    Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable ignored],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit, Arguments: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom invalid }, Expr.Tuple details]
                        }]
                    } reject
                } || !Independent(
                    unused,
                    head,
                    rest,
                    a,
                    b,
                    ignored
                ) || !DistinctBindings(a, b, head)
                || !MatchesVariables(
                    details.Items,
                    a,
                    b,
                    head
                ) || !owner.ResolvesErlangBif(reject))
            {
                return false;
            }

            var digits = new Dictionary<Integer, RegisterArithmeticPlan>();
            var accepted = new Dictionary<Integer, Expr.Call>();
            var denied = new Dictionary<Integer, (Expr.Call Exit, Atom Tag)>();
            foreach (var row in rows.Skip(3).SkipLast(1))
            {
                if (row.Patterns is not [var mode, Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }], Tail: var suffix },
                    Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, Erlang.Pattern.Variable value]
                    || !DistinctBindings(left, right) || row.Body is not Expr.Call call)
                {
                    return false;
                }

                if (mode is Erlang.Pattern.Variable flag && suffix is Erlang.Pattern.Variable tail
                    && DistinctBindings(
                        flag,
                        tail,
                        left,
                        right,
                        value
                    )
                    && accepted.Count == 0 && denied.Count == 0 && HasOrdinaryClosedTryTarget(call)
                    && call.Arguments is [Expr.Variable pass, Expr.Variable list, Expr.Binary first, Expr.Binary second, Expr.Binary last]
                    && pass.Name == flag.Name && list.Name == tail.Name)
                {
                    // The list and the flag stay live while the arithmetic
                    // arguments compete for the free low registers.
                    var inputs = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        [flag.Name] = 0,
                        [left.Name] = 2,
                        [right.Name] = 3,
                        [value.Name] = 4,
                        [tail.Name] = 6
                    };
                    var plan = PlanRegisterArithmetic(
                        [pass, first, second, list, last],
                        inputs,
                        7,
                        true,
                        reuseLowestAvailable: true
                    );
                    if (call.Function != function.Name || plan is null
                        || !plan.Outputs.Select(op => op.Register).SequenceEqual([0, 1, 2, 6, 4])
                        || !digits.TryAdd(key, plan))
                    {
                        return false;
                    }
                }
                else if (suffix is null && mode is Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    && denied.Count == 0 && DistinctBindings(left, right, value)
                    && HasOrdinaryClosedTryTarget(call)
                    && call.Arguments is [Expr.Variable x, Expr.Variable y, Expr.Variable z, Expr.Literal marker]
                    && x.Name == left.Name && y.Name == right.Name && z.Name == value.Name && marker.Value.Equals(key))
                {
                    if (!accepted.TryAdd(key, call))
                    {
                        return false;
                    }
                }
                else if (suffix is null && mode is Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                    && Independent(left, right, value) && call.Function == AutoImportNames.Exit && owner.ResolvesErlangBif(call)
                    && call.Arguments is [Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom tag },
                        Expr.Tuple { Items: [Expr.Literal token, Expr.Variable l, Expr.Variable r] }]
                    }]
                    && token.Value.Equals(key) && l.Name == left.Name && r.Name == right.Name)
                {
                    if (!denied.TryAdd(key, (call, tag)))
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            if (digits.Count < 2 || accepted.Count < 2 || denied.Count < 2
                || !HasForwardedEntryFact(function, 0, IsBooleanPredicateLiteral))
            {
                return false;
            }

            int more = Label();
            int checkBoundary = Label();
            int scan = Label();
            int partition = Label();
            int negative = Label();
            int bad = Label();
            owner.EmitNilTest(XRegisterTag, 1, checkBoundary);
            EmitColumnComparison(2, count, checkBoundary);
            EmitColumnComparison(3, remaining, more);
            done();
            Mark(more);
            emitPartial();
            Mark(checkBoundary);
            EmitColumnComparison(3, boundary, scan);
            full();
            Mark(scan);
            owner.EmitNonemptyList(1, partition);
            owner.EmitListParts(
                1,
                XRegisterTag,
                5,
                XRegisterTag,
                6
            );
            int entry = owner.LocalCallTarget(function.Name, function.Arity, entries[(function.Name, function.Arity)]);
            Dispatch(
                digits.Keys,
                5,
                partition,
                key =>
            {
                EmitRegisterArithmetic(digits[key], location);
                owner.EmitArgumentMoves([(3, 2), (2, 1), (1, 6)], []);
                EmitTailLocal(entry, function.Arity, null);
            }
            );

            Mark(partition);
            EmitColumnComparison(0, new Atom(ErlangBooleanAtoms.True), negative);
            owner.EmitNonemptyList(1, failure);
            owner.EmitListParts(
                1,
                XRegisterTag,
                0,
                XRegisterTag,
                5
            );
            Dispatch(
                accepted.Keys,
                0,
                bad,
                key =>
            {
                owner.EmitNilTest(XRegisterTag, 5, bad);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(key, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                var call = accepted[key];
                int target = owner.LocalCallTarget(call.Function, 4, entries[(call.Function, 4)]);
                EmitTailLocal(target, 4, null);
            }
            );

            Mark(negative);
            owner.EmitNonemptyList(1, failure);
            owner.EmitListParts(
                1,
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            Dispatch(
                denied.Keys,
                0,
                bad,
                key =>
            {
                owner.EmitNilTest(XRegisterTag, 4, bad);
                EmitOwnedRecordHeap(7, 4);
                owner.Op(PutTuple, XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 3);
                Exit(denied[key].Exit, denied[key].Tag);
            }
            );

            Mark(bad);
            EmitOwnedRecordHeap(7, 4);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 2),
                (XRegisterTag, 3),
                (XRegisterTag, 0)
            );
            Exit(reject, invalid);

            return true;

            static bool Independent(params Erlang.Pattern.Variable[] vars) => DistinctBindings(vars.Where(v => !IsWildcard(v)).ToArray());

            Action? ReturnPlan(Clause clause)
            {
                if (!Independent(clause.Patterns.OfType<Erlang.Pattern.Variable>().ToArray())
                    || clause.Body is not Expr.Tuple product)
                {
                    return null;
                }

                var fields = new List<(int Register, Atom? Tag)>();
                var patterns = clause.Patterns.ToArray();
                foreach (var item in product.Items)
                {
                    if (item is Expr.Literal { Value: Atom tag })
                    {
                        fields.Add((-1, tag));
                    }
                    else if (item is Expr.Variable variable && variable.Name != VariableScopeNames.Wildcard
                        && Array.FindIndex(patterns, p => p is Erlang.Pattern.Variable v && v.Name == variable.Name) is >= 0 and var index)
                    {
                        fields.Add((index, null));
                    }
                    else
                    {
                        return null;
                    }
                }

                return () =>
                {
                    int live = fields.Select(field => field.Register).DefaultIfEmpty(-1).Max() + 1;
                    EmitOwnedRecordHeap(fields.Count + 1, live);
                    owner.EmitTagMatchTuple(
                        0,
                        fields.Select(field => field.Tag is { } atom
                        ? ((int)AtomTag, owner.Intern(atom.Name)) : ((int)XRegisterTag, field.Register)).ToArray()
                    );
                    owner.instructions.WriteByte(Return);
                };
            }

            void Dispatch(
                IEnumerable<Integer> keys,
                int register,
                int fallback,
                Action<Integer> emit
            )
            {
                var schedule = keys.OrderByDescending(key => key.Value).Select(key => (Key: key, Start: Label())).ToArray();
                EmitIntegerColumn(register, fallback, schedule);
                foreach (var (key, start) in schedule)
                {
                    Mark(start);
                    emit(key);
                }
            }

            void Exit(Expr.Call call, Atom tag)
            {
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
                owner.EmitCallLine(call, location);
                owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 1));
            }
        }

        // Keep the source list available on the failure edge. Once a
        // non-empty input is proved, reuse its register for the tail.
        // Checking the head before the call limits the frame to the
        // values live across that call.
        private bool TryEmitMaskedListCursor(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable position, Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Integer end }, Erlang.Pattern.Variable acc],
                    Body: Expr.Tuple
                    {
                        Items: [
                            Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                            DynamicRemote: false, Arguments: [Expr.Variable reverseInput]
                        } reverse,
                            Expr.Variable rest, Expr.Variable finalPosition]
                    }
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Literal { Value: Integer boundary }, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable unused], Tail: Erlang.Pattern.Variable remaining
                    }, Erlang.Pattern.Variable total, Erlang.Pattern.Variable buffer],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Literal { Value: Integer reset }, Expr.Variable after,
                        Expr.Variable size, Expr.Variable state]
                    } skip
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable index, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable count, Erlang.Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.List
                            {
                                Items: [Expr.Call
                                {
                                    Arguments: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable first, Right: Expr.Literal { Value: Integer mask }
                                    } check]
                                } project], Tail: Expr.Variable previous
                            }
                        },
                            Expr.Call
                        {
                            Arguments: [Expr.Binary increment,
                                Expr.List { Items: [Expr.Binary update], Tail: Expr.Variable suffix },
                                Expr.Binary decrement, Expr.Variable result]
                        } recur]
                    }
                },
                {
                    Guard: null,
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit, Arguments: [
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple detail] }]
                    } exit
                } fallback]
                || !DistinctBindings(position, input, acc) || reverseInput.Name != acc.Name || rest.Name != input.Name
                || finalPosition.Name != position.Name || !DistinctBindings(remaining, total, buffer)
                || !IsWildcard(unused) && !DistinctBindings(
                    unused,
                    remaining,
                    total,
                    buffer
                )
                || after.Name != remaining.Name || size.Name != total.Name || state.Name != buffer.Name
                || !DistinctBindings(
                    index,
                    head,
                    tail,
                    count,
                    saved,
                    next
                ) || first.Name != head.Name
                || previous.Name != saved.Name || suffix.Name != tail.Name || result.Name != next.Name
                || !HasOrdinaryClosedTryTarget(project) || !HasOrdinaryClosedTryTarget(recur) || !HasOrdinaryClosedTryTarget(skip)
                || skip.Function != function.Name || recur.Function != function.Name || !owner.ResolvesErlangBif(exit)
                || !HasUnconditionalParameters(fallback) || !MatchesVariables(detail.Items, fallback.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return false;
            }

            var inputs = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [next.Name] = 0,
                [index.Name] = 1,
                [head.Name] = 2,
                [count.Name] = 3
            };
            var slots = new Dictionary<int, int> { [1] = 4, [2] = 0, [3] = 3 };
            var facts = new Dictionary<int, PairFacts> { [2] = PairFacts.Integer };
            var plan = PlanRegisterArithmetic(
                [result, increment, update, decrement],
                inputs,
                inputs.Count,
                true,
                facts,
                slots,
                true
            );
            if (plan is null || plan.Outputs.Where((operand, i) => operand.Register != i || operand.RegisterTag != XRegisterTag).Any())
            {
                return false;
            }

            int consume = Label();
            int projectHead = Label();
            int failed = Label();
            EmitColumnComparison(2, end, consume);
            EmitFrameAllocation(function.Arity, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(reverse, location);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 0),
                (YRegisterTag, 0),
                (YRegisterTag, 1)
            );
            owner.EmitFrameReturn(2);

            Mark(consume);
            EmitColumnComparison(0, boundary, projectHead);
            owner.EmitNonemptyList(1, failed);
            owner.Op(GetTail, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(reset, 0);
            int entry = owner.LocalCallTarget(function.Name, function.Arity, entries[(function.Name, function.Arity)]);
            EmitTailLocal(entry, function.Arity, null);

            Mark(projectHead);
            owner.EmitNonemptyList(1, failed);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            var at = location;
            owner.EmitArithmeticLine(check.SourceLine, ref at);
            EmitCheckedArithmetic(check.Operator, 5);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(mask);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(6, 5);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(0, 4);
            owner.MoveToX0(XRegisterTag, 5);
            at = EmitBranchCall(project, at);
            EmitOwnedRecordHeap(2, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                2,
                0
            );
            EmitRegisterArithmetic(plan, at);
            EmitOwnedRecordHeap(2, 4);
            EmitFormatCons(
                XRegisterTag,
                2,
                YRegisterTag,
                1,
                2
            );
            owner.EmitArgumentMoves([(0, 1), (1, 2), (2, 3), (3, 0)], []);
            EmitTailLocal(entry, function.Arity, 5);

            Mark(failed);
            EmitOwnedRecordHeap(8, function.Arity);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 0),
                (XRegisterTag, 1),
                (XRegisterTag, 2),
                (XRegisterTag, 3)
            );
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
            owner.EmitCallLine(exit, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, exit.Function, 1));

            return true;
        }

        private bool TryEmitProjectedCallList(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    { Items: [Expr.Match, .., Expr.List { Tail: null } list] } sequence
                } clause]
                || !HasUnconditionalParameters(clause) || list.Items.Count < 2
                || list.Items.Count >= FirstReservedXRegister || function.Arity >= FirstReservedXRegister
                || sequence.Items.Count - 1 > list.Items.Count)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(input => input.Name).ToArray();
            var producers = new List<EntryCall>();
            var sources = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var item in sequence.Items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call call }
                    || IsWildcard(binding) || parameters.Contains(binding.Name, StringComparer.Ordinal)
                    || !sources.TryAdd(binding.Name, producers.Count)
                    || ReadEntryCall(call, producers.Count == 0 ? parameters : []) is not { } producer)
                {
                    return false;
                }

                producers.Add(producer);
            }

            int slots = producers.Count - 1;
            var projections = new List<(int Source, Expr.Binary? Shift, long Count, Expr.Binary Mask, long Bits)>();
            int[] lastRead = Enumerable.Repeat(-1, producers.Count).ToArray();
            bool retain = list.Items[^1] is Expr.Variable final
                && sources.TryGetValue(final.Name, out int returned) && returned == slots;
            foreach (var item in list.Items.Take(list.Items.Count - (retain ? 1 : 0)))
            {
                if (item is not Expr.Binary { Operator: ErlangOperators.BitwiseAnd } mask
                    || !ReadBound(mask.Right, out long bits) || bits <= 0 || bits > OtpSizeUpperBound)
                {
                    return false;
                }

                var shift = mask.Left as Expr.Binary;
                long count = 0;
                if (shift is not null && (shift.Operator != ErlangOperators.ShiftRight
                        || !ReadBound(shift.Right, out count) || count <= 0 || count > OtpSizeUpperBound)
                    || (shift?.Left ?? mask.Left) is not Expr.Variable input
                    || !sources.TryGetValue(input.Name, out int source))
                {
                    return false;
                }

                lastRead[source] = projections.Count;
                projections.Add((source, shift, count, mask, bits));
            }

            if (lastRead.Any(position => position < 0))
            {
                return false;
            }

            // Only earlier results cross a call. Allocate those slots in
            // reverse definition order, leaving the final result in X0.
            EmitFrameAllocation(EntryCallLiveCount(producers[0], parameters), slots);
            EmitFrameInitialization(0, slots);
            var previous = location;
            for (int index = 0; index < producers.Count; index++)
            {
                var producer = producers[index];
                EmitEntryCall(producer, previous);
                previous = CallLocation(producer.Call, previous);
                if (index < slots)
                {
                    SaveOutgoingX(0, slots - index - 1);
                }
            }

            // Emit the partial operations left to right. Integer facts become
            // available only after the first successful operation on a value.
            var proven = new bool[producers.Count];
            int live = 1;
            var results = new List<int>();
            foreach (var (source, shift, count, mask, bits) in projections)
            {
                bool inX = source == slots;
                int destination = inX && !retain && lastRead[source] == results.Count ? 0 : live;
                int register = inX ? 0 : slots - source - 1;
                int tag = inX ? XRegisterTag : YRegisterTag;
                if (shift is not null)
                {
                    Project(shift, count);
                    register = destination;
                    tag = XRegisterTag;
                }

                Project(mask, bits);
                results.Add(destination);

                void Project(Expr.Binary operation, long operand)
                {
                    owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                    EmitCheckedArithmetic(operation.Operator, live);
                    if (proven[source])
                    {
                        owner.EmitTypedRegister(
                            register,
                            IntegerTypeBits,
                            registerTag: tag
                        );
                    }
                    else
                    {
                        owner.Operand(tag, register);
                    }

                    owner.Operand(BeamWire.IntegerTag, operand);
                    owner.Operand(XRegisterTag, destination);
                    proven[source] = true;
                    live = Math.Max(live, destination + 1);
                }
            }

            if (retain)
            {
                results.Add(0);
            }

            // Each cons frees both inputs. Reuse the lowest expired X slot.
            EmitOwnedRecordHeap(ConsHeapWords * results.Count, live);
            int tail = results[^1];
            owner.Op(PutList, XRegisterTag, tail);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, tail);
            for (int index = results.Count - 2; index >= 0; index--)
            {
                int head = results[index];
                owner.Op(PutList, XRegisterTag, head);
                owner.Operand(XRegisterTag, tail);
                tail = Math.Min(head, tail);
                owner.Operand(XRegisterTag, tail);
            }

            owner.EmitFrameReturn(slots);

            return true;
        }

        private bool TryEmitMaskedList(FunctionDefinition function)
        {
            if (TryEmitProjectedCallList(function))
            {
                return true;
            }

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
