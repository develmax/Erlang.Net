using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        private bool TryEmitDeferredCallArguments(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Clauses switch
            {
                [{ Guard: null } clause] => TryEmitBinaryKeyDecision(clause),
                [{ Guard: null } first, { Guard: null } rest] => TryEmitDelayedPairList(first, rest),
                _ => false
            };
        }

        // The binary segment can read the incoming X register directly. Keep
        // both the original key and the decoded value live on the failure edges.
        private bool TryEmitBinaryKeyDecision(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.BinaryToTerm, Arguments: [Expr.Bits bits], DynamicRemote: false } decode,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom stop }], Body: Expr.Literal { Value: Atom result } },
                        {
                            Guard: null, Patterns: [Pattern.Variable value], Body: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Function: AutoImportNames.Hd, DynamicRemote: false,
                                    Arguments: [Expr.Call
                                    {
                                        Function: AutoImportNames.AtomToList, DynamicRemote: false,
                                        Arguments: [Expr.Variable text]
                                    } convert]
                                } head,
                                Clauses: [
                                {
                                    Patterns: [Pattern.Literal { Value: Integer code }],
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Greater, Left: Expr.Variable key,
                                        Right: Expr.Literal { Value: Integer bound }
                                    },
                                    Body: Expr.Call
                                    {
                                        Arguments: [Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                                            Left: Expr.Variable original, Right: Expr.Literal { Value: Integer constant }
                                        } step]
                                    } retry
                                },
                                { Guard: null, Patterns: [Pattern.Literal { Value: Integer same }], Body: Expr.Literal fallback },
                                { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Variable keep }]
                            }
                        }]
                    }
                }
                || !DistinctBindings(input, value) || !stop.Equals(result) || code.Value != same.Value
                || input.Name != key.Name || input.Name != original.Name || text.Name != value.Name || keep.Name != value.Name
                || !owner.ResolvesErlangBif(decode) || !owner.ResolvesErlangBif(head) || !owner.ResolvesErlangBif(convert)
                || !TryResolveOrdinaryCallTarget(retry, out _)
                || bound.Value < BeamBinaryExtractRangeLimits.MinimumEncodedInteger || bound.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
            {
                return false;
            }

            var segments = ReadBinaryConstruction(bits);
            if (segments is not [{ Bytes: not null },
                {
                    Kind: BitSegmentTypes.Integer, Bytes: null,
                    Value: Expr.Variable source, Size: Expr.Literal { Value: Integer size }
                }]
                || source.Name != input.Name || size.Value < 0)
            {
                return false;
            }

            int nonempty = Label();
            int exhausted = Label();
            int unchanged = Label();
            var at = location;
            owner.EmitArithmeticLine(bits.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                1,
                BinaryConstructionResultUnit(segments),
                1,
                segments.Count
            );
            EmitBinaryConstructionSegment(segments[0]);
            EmitBinaryConstructionSegment(segments[1]);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(size);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(decode, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, nonempty);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(stop);
            owner.EmitFrameReturn(2);
            Mark(nonempty);
            at = EmitBranchCall(convert, at);
            owner.EmitCallLine(head, at);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, head.Function, 1));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                UtfSegmentLimits.MaximumScalar
            );
            owner.LiteralOperand(code);
            owner.Op(IsLess, LabelTag, exhausted);
            owner.LiteralOperand(bound);
            owner.Operand(YRegisterTag, 1);
            owner.EmitArithmeticLine(step.SourceLine, ref at);
            EmitCheckedArithmetic(step.Operator, 0);
            owner.EmitTypedRegister(
                1,
                AnyTypeBits,
                lower: (long)bound.Value,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(constant);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(retry, 2, at);
            Mark(exhausted);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(unchanged);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        // Schedule the effectful leaves left to right. Pair and cons nodes
        // have no exceptional edges and can share a single final heap check.
        private bool TryEmitDelayedPairList(Clause first, Clause rest)
        {
            if (first.Patterns is not [Pattern.Variable direct, Pattern.Literal { Value: Integer match }]
                || first.Body is not Expr.Call { Arguments: [Expr.List { Items: var plain, Tail: null }] } baseCall
                || plain is not [Expr.Call { Arguments: [Expr.Variable read] }, ..] || !DistinctBindings(direct) || read.Name != direct.Name || !TryResolveOrdinaryCallTarget(baseCall, out _)
                || plain.Count < 2 || plain.Skip(1).Any(x => x is not Expr.Call { Arguments: [] })
                || !plain.Cast<Expr.Call>().All(call => TryResolveOrdinaryCallTarget(call, out _))
                || rest.Patterns is not [Pattern.Variable a, Pattern.Variable b] || !DistinctBindings(a, b)
                || rest.Body is not Expr.Call { Arguments: [Expr.List { Items: var pairs, Tail: null }] } finish
                || !TryResolveOrdinaryCallTarget(finish, out _) || pairs.Count < 3
                || pairs.Any(pair => pair is not Expr.Tuple { Items: [Expr.Literal, Expr.Call] }))
            {
                return false;
            }

            var items = pairs.Cast<Expr.Tuple>().Select(pair => (Key: ((Expr.Literal)pair.Items[0]).Value, Call: (Expr.Call)pair.Items[1])).ToArray();
            if (!items.All(item => TryResolveOrdinaryCallTarget(item.Call, out _))
                || items[^1].Call.Arguments is not [Expr.Variable last, Expr.Literal end] || last.Name != a.Name
                || items[^2].Call.Arguments is not [Expr.Variable penultimate, Expr.Call { Arguments: [] } producer]
                || penultimate.Name != b.Name || !TryResolveOrdinaryCallTarget(producer, out _))
            {
                return false;
            }

            var children = new List<(Expr.Call Left, Term Value, Expr.Call Right, Expr.Call Join)>();
            foreach (var item in items[..^2])
            {
                if (item.Call.Arguments is not [Expr.Call { Arguments: [Expr.Literal key, Expr.Variable right] } leftCall,
                    Expr.Call { Arguments: [Expr.Variable both, Expr.Variable second] } rightCall]
                    || both.Name != a.Name || right.Name != b.Name || second.Name != b.Name
                    || !TryResolveOrdinaryCallTarget(leftCall, out _) || !TryResolveOrdinaryCallTarget(rightCall, out _))
                {
                    return false;
                }
                children.Add((leftCall, key.Value, rightCall, item.Call));
            }

            int otherwise = Label();
            owner.Op(ExactEqualTest, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(match);
            EmitFrameAllocation(1, plain.Count - 1);
            EmitFrameInitialization(0, plain.Count - 1);
            var at = location;
            for (int i = 0; i < plain.Count; i++)
            {
                at = EmitBranchCall((Expr.Call)plain[i], at);
                if (i < plain.Count - 1)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        plain.Count - i - 2
                    );
                }
            }
            EmitOwnedRecordHeap(ConsHeapWords * plain.Count, 1);
            owner.EmitListFromCallResults(plain.Count - 1);
            EmitBranchTail(baseCall, plain.Count - 1, at);

            Mark(otherwise);
            at = location;
            int slots = items.Length;
            int x = slots - 1;
            int y = slots - 2;
            EmitFrameAllocation(2, slots);
            EmitFrameInitialization(0, y);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                y
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                x
            );
            int free = y;
            foreach (var child in children)
            {
                if (free != y)
                {
                    ReloadOutgoingY(y, 1);
                }
                owner.EmitConstant(child.Value, 0);
                at = EmitBranchCall(child.Left, at);
                free--;
                ReloadOutgoingY(x, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    free
                );
                ReloadOutgoingY(y, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                at = EmitBranchCall(child.Right, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(free, 0);
                EmitFrameInitialization(free, free + 1);
                at = EmitBranchCall(child.Join, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    free
                );
            }

            // The second parameter dies here. Move the last partial result
            // into its slot and trim the released prefix before the next call.
            at = EmitBranchCall(producer, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(y, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                y
            );
            EmitRangeTrim(1, slots - 1);
            at = EmitBranchCall(items[^2].Call, at);
            owner.Op(Swap, YRegisterTag, x - 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(end.Value, 1);
            at = EmitBranchCall(items[^1].Call, at);

            EmitOwnedRecordHeap(items.Length * (ConsHeapWords + 3), 1);
            for (int i = items.Length - 1; i >= 0; i--)
            {
                bool lastItem = i == items.Length - 1;
                int register = lastItem ? 0 : 1;
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(items[i].Key);
                if (lastItem)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    int slot = i == x - 1 ? x - 1 : i == y - 1 ? y - 1 : y - 2 - i;
                    owner.Operand(YRegisterTag, slot);
                }
                EmitBranchCons(() => owner.Operand(XRegisterTag, register), lastItem ? null : 0, 0);
            }
            EmitBranchTail(finish, slots - 1, at);

            return true;
        }

        private bool TryEmitDelayedListConstructors(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            return TryEmitConstantWidthList(function, clause) || TryEmitDeferredPairOutput(clause, failure);
        }

        private Integer? ReadClosedIntegerOperand(FunctionDefinition function, int position)
        {
            var signature = (function.Name, function.Arity);
            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            if (owner.exportedFunctions.Contains(signature) || sites.Indirect.Contains(signature)
                || !sites.Direct.TryGetValue(signature, out var calls))
            {
                return null;
            }

            Integer? common = null;
            foreach (var site in calls)
            {
                if (site.InNestedScope)
                {
                    return null;
                }

                Expr argument = site.Call.Arguments[position];
                if (argument is Expr.Variable variable)
                {
                    if (FindPriorAtomBinding(site, variable.Name) is not { } definition)
                    {
                        return null;
                    }

                    argument = definition;
                }

                if (!AttributeLiteral.TryNormalizeConstant(argument, out Term term)
                    || term is not Integer literal || common is not null && !common.Equals(literal))
                {
                    return null;
                }

                common = literal;
            }

            return common;
        }

        private bool TryEmitConstantWidthList(FunctionDefinition function, Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable width, Pattern.Variable first, Pattern.Variable second, Pattern.Variable suffix],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable saved,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Call
                                {
                                    Arguments: [var prefix, Expr.List { Tail: null, Items: [Expr.Variable a, Expr.Variable b] }]
                                } prepare]
                            } reduce
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable size,
                            Value: Expr.Call { Arguments: [Expr.Variable measured] } measure
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable remaining,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable total, Right: Expr.Variable length
                            } difference
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable assembled,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.List
                                {
                                    Tail: null, Items: [var before, Expr.Variable lhs, var between, Expr.Variable rhs, var after]
                                }]
                            } combine
                        },
                            Expr.Call
                        {
                            Arguments: [Expr.Variable specification, Expr.List { Tail: null, Items: [Expr.Variable x, Expr.Variable y] }]
                        } finish]
                    }
                }
                || !DistinctBindings(
                    width,
                    first,
                    second,
                    suffix,
                    saved,
                    size,
                    remaining,
                    assembled
                )
                || a.Name != first.Name || b.Name != second.Name || measured.Name != suffix.Name
                || total.Name != width.Name || length.Name != size.Name || lhs.Name != remaining.Name || rhs.Name != size.Name
                || specification.Name != assembled.Name || x.Name != saved.Name || y.Name != suffix.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(reduce, out _)
                || !TryResolveOrdinaryCallTarget(measure, out _) || !TryResolveOrdinaryCallTarget(combine, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term template)
                || !AttributeLiteral.TryNormalizeConstant(before, out Term left)
                || !AttributeLiteral.TryNormalizeConstant(between, out Term middle)
                || !AttributeLiteral.TryNormalizeConstant(after, out Term right)
                || ReadClosedIntegerOperand(function, 0) is not { } fixedWidth)
            {
                return false;
            }

            // Only the suffix and the reduced first result survive another call.
            EmitFrameAllocation(function.Arity, 2, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            owner.EmitConstant(template, 0);
            var at = EmitBranchCall(prepare, location);
            at = EmitBranchCall(reduce, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(measure, at);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            EmitCheckedArithmetic(difference.Operator, 1);
            owner.LiteralOperand(fixedWidth);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(8, 2);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Term.List(right));
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.LiteralOperand(middle), 0, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.LiteralOperand(left), 0, 0);
            at = EmitBranchCall(combine, at);
            EmitOwnedRecordHeap(4, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 1, 1);
            EmitBranchTail(finish, 2, at);

            return true;
        }

        private bool TryEmitDeferredPairOutput(Clause clause, int failure)
        {
            Expr output;
            var calls = new List<(Expr.Call Lookup, Term Key)>();
            var bound = new List<Pattern.Variable>();
            var variables = new List<Pattern.Variable>();
            if (clause.Patterns is [Pattern.List { Tail: null, Items: [Pattern.Variable first, Pattern.Variable second] }])
            {
                variables.Add(first);
                variables.Add(second);
                output = clause.Body;
            }
            else if (clause.Patterns is [Pattern.Variable source] && clause.Body is Expr.Sequence { Items.Count: >= 4 } sequence)
            {
                bound.Add(source);
                foreach (var item in sequence.Items.SkipLast(1))
                {
                    if (item is not Expr.Match
                        {
                            Pattern: Pattern.Variable result,
                            Value: Expr.Call { Arguments: [var key, Expr.Variable data] } lookup
                        }
                        || data.Name != source.Name || !TryResolveOrdinaryCallTarget(lookup, out _)
                        || !AttributeLiteral.TryNormalizeConstant(key, out Term selector))
                    {
                        return false;
                    }

                    calls.Add((lookup, selector));
                    variables.Add(result);
                }

                output = sequence.Items[^1];
            }
            else
            {
                return false;
            }

            bound.AddRange(variables);
            if (!DistinctBindings(bound.ToArray())
                || output is not Expr.List
                {
                    Tail: null, Items: [Expr.Tuple { Items: [var firstTag, var firstBody] }, .., var last]
                } list
                || !AttributeLiteral.TryNormalizeConstant(firstTag, out Term header))
            {
                return false;
            }

            bool singleton = firstBody is Expr.List;
            if (firstBody is Expr.List { Items: [var only], Tail: null })
            {
                firstBody = only;
            }

            if (firstBody is not Expr.Tuple { Items: [var keySource, Expr.Variable saved] }
                || saved.Name != variables[0].Name || !AttributeLiteral.TryNormalizeConstant(keySource, out Term title))
            {
                return false;
            }

            var literals = new Stack<Term>();
            foreach (var item in list.Items.Skip(1).SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(item, out Term literal))
                {
                    return false;
                }

                literals.Push(literal);
            }

            // Only literal-key constructors and references can move across the final call.
            var wrappers = new Stack<Term>();
            while (last is Expr.Tuple { Items: [var tag, var nested] })
            {
                if (!AttributeLiteral.TryNormalizeConstant(tag, out Term label))
                {
                    return false;
                }

                wrappers.Push(label);
                last = nested;
            }

            var pairs = new Stack<(Term Tag, int Slot)>();
            int frame = variables.Count - 1;
            int sourceSlot = frame - 1;
            if (last is Expr.List { Tail: { } remainder } inner)
            {
                if (inner.Items.Count != variables.Count - 2)
                {
                    return false;
                }

                for (int index = 0; index < inner.Items.Count; index++)
                {
                    if (inner.Items[index] is not Expr.Tuple { Items: [var label, Expr.Variable value] }
                        || !AttributeLiteral.TryNormalizeConstant(label, out Term name)
                        || value.Name != variables[index + 1].Name)
                    {
                        return false;
                    }

                    pairs.Push((name, SavedSlot(index + 1)));
                }

                last = remainder;
            }

            if (last is not Expr.Call consume || !TryResolveOrdinaryCallTarget(consume, out _)
                || pairs.Count != variables.Count - 2)
            {
                return false;
            }

            if (calls.Count == 0)
            {
                if (consume.Arguments is not [Expr.Variable argument] || argument.Name != variables[^1].Name)
                {
                    return false;
                }

                // Keep X0 intact for function_clause until all proper-list tests have succeeded.
                owner.EmitNonemptyList(0, failure);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitNonemptyList(2, failure);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    2
                );
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                EmitFrameAllocation(4, frame);
                SaveOutgoingX(1, SavedSlot(0));
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(consume, location);
            }
            else
            {
                if (consume.Arguments is not [Expr.Fun { SelfName: null } closure, Expr.Variable argument]
                    || argument.Name != variables[^1].Name
                    || ClosureCaptures.Capture(closure, bound.ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal)).Count != 0)
                {
                    return false;
                }

                EmitBranchFrame(1, frame - 1);
                var at = location;
                for (int index = 0; index < calls.Count; index++)
                {
                    if (index == 0)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                    }
                    else
                    {
                        ReloadOutgoingY(sourceSlot, 1);
                    }

                    // The final use of the original argument releases its Y slot for the preceding result.
                    if (index == calls.Count - 1)
                    {
                        SaveOutgoingX(0, sourceSlot);
                    }

                    owner.EmitConstant(calls[index].Key, 0);
                    at = EmitBranchCall(calls[index].Lookup, at);
                    if (index < calls.Count - 2)
                    {
                        SaveOutgoingX(0, SavedSlot(index));
                    }
                }

                owner.EmitClosureAllocation(0, 1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                EmitGeneralClosure(closure, heapChecked: true);
                EmitBranchCall(consume, at);
            }

            const int pairWords = 3;
            const int consWords = 2;
            int words = pairWords * (2 + pairs.Count + wrappers.Count)
                + consWords * (list.Items.Count + pairs.Count + (singleton ? 1 : 0));
            EmitOwnedRecordHeap(words, 1);
            Pair(
                title,
                YRegisterTag,
                SavedSlot(0),
                1
            );
            if (singleton)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            }

            foreach (var pair in pairs)
            {
                Pair(
                    pair.Tag,
                    YRegisterTag,
                    pair.Slot,
                    2
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
            }

            foreach (var wrapper in wrappers)
            {
                Pair(
                    wrapper,
                    XRegisterTag,
                    0,
                    0
                );
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            foreach (var literal in literals)
            {
                EmitBranchCons(() => owner.LiteralOperand(literal), 0, 0);
            }

            Pair(
                header,
                XRegisterTag,
                1,
                1
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(frame);

            return true;

            int SavedSlot(int index) => index == frame - 1 ? sourceSlot : frame - 2 - index;

            void Pair(
                Term key,
                int tag,
                int reg,
                int destination
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 2, destination);
                owner.LiteralOperand(key);
                owner.Operand(tag, reg);
            }
        }

        private const int SharedTupleFrame = -1;
        private const int TupleFallbackFrame = -2;
        internal IReadOnlyDictionary<int, int>? TupleFrames { get; private set; }

        private bool TryEmitDeferredArityCall(Clause clause, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || clause is not { Guard: null, Patterns: [Pattern.Tuple tuple] }
                || !HasTupleTag(tuple, out Atom tag) || tuple.Items.Count < 2
                || tuple.Items.Count >= FirstReservedXRegister
                || tuple.Items.Skip(1).Any(field => field is not Erlang.Pattern.Variable { Name: not VariableScopeNames.Wildcard }))
            {
                return false;
            }

            string[] fields = tuple.Items.Skip(1).Cast<Pattern.Variable>().Select(field => field.Name).ToArray();
            if (fields.Distinct(StringComparer.Ordinal).Count() != fields.Length)
            {
                return false;
            }

            // The enclosing select_tuple_arity proves every field exists. Keep
            // X0 untouched until the last possible function_clause failure.
            if (clause.Body is Expr.Tuple { Items: [Expr.Literal { Value: Atom resultTag }, Expr.Call call] }
                && call.Arguments.Count == fields.Length
                && call.Arguments.OfType<Expr.Variable>().Select(argument => argument.Name).SequenceEqual(fields)
                && ReadEntryCall(call, [fields[^1], .. fields.SkipLast(1)]) is { } direct)
            {
                owner.EmitTupleTagTest(tag, failure);
                EmitFrameAllocation(1, 0);
                for (int index = 1; index <= fields.Length; index++)
                {
                    owner.EmitTuplePart(0, index, index == fields.Length ? 0 : index);
                }

                EmitEntryCall(direct);
                EmitTaggedRegisterResult(resultTag);
                owner.EmitFrameReturn(0);

                return true;
            }

            if (fields.Length < 2 || clause.Body is not Expr.Call tail
                || tail.Arguments.Count != fields.Length || tail.Arguments[^1] is not Expr.Call nested
                || !tail.Arguments.SkipLast(1).OfType<Expr.Variable>().Select(variable => variable.Name).SequenceEqual(fields.SkipLast(1))
                || nested.Arguments is not [Expr.Variable input] || input.Name != fields[^1]
                || ReadEntryCall(nested, [input.Name]) is not { } producer
                || !TryResolveOrdinaryCallTarget(tail, out string? target)
                || target is not null && IsTrappingTailBif(target, tail.Function, fields.Length))
            {
                return false;
            }

            // Only values crossing the inner call must be available before
            // allocation. Project the last field directly into X0 afterwards.
            int frame = fields.Length - 1;
            owner.EmitTuplePart(0, 0, 1);
            for (int index = 0; index < frame; index++)
            {
                owner.EmitTuplePart(0, index + 1, index + 2);
            }

            owner.EmitAtomTest(1, tag.Name, failure);
            EmitFrameAllocation(frame + 2, frame);
            var loads = new List<(int Destination, int Source)>();
            for (int slot = 0; slot < frame; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    slot + 2,
                    YRegisterTag,
                    slot
                );
                loads.Add((slot, slot));
            }

            owner.EmitTuplePart(0, fields.Length, 0);
            EmitEntryCall(producer);
            owner.EmitOrderedTailMoves([(frame, 0)], [], loads);
            EmitPreparedFrameTail(
                new EntryCall(
                    tail,
                    target,
                    [],
                    []
                ),
                CallLocation(nested, location),
                frame
            );

            return true;
        }

        private bool TryEmitTaggedExitColumn(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Arity != 1 || function.Clauses.Count < 2)
            {
                return false;
            }

            int width = 0;
            var arms = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            bool hasExit = false;
            foreach (Clause row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] fields }]
                    }
                    || fields.Count < 2 || width != 0 && fields.Count != width || arms.ContainsKey(tag)
                    || !IndependentVariables(fields.Skip(1)))
                {
                    return false;
                }

                width = fields.Count;
                if (AttributeLiteral.TryNormalizeConstant(row.Body, out Term result))
                {
                    arms.Add(tag, () =>
                    {
                        owner.EmitConstant(result, 0);
                        owner.instructions.WriteByte(Return);
                    });
                    continue;
                }

                if (row.Body is not Expr.Call
                    {
                        DynamicRemote: false,
                        Function: AutoImportNames.Exit or AutoImportNames.Throw, Arguments: [Expr.Variable reason]
                    } call
                    || !owner.ResolvesErlangBif(call)
                    || fields.ToList().FindIndex(item => item is Pattern.Variable field
                        && !IsWildcard(field) && field.Name == reason.Name) is not (> 0 and var index))
                {
                    return false;
                }

                hasExit = true;
                arms.Add(tag, () =>
                {
                    owner.EmitTuplePart(0, index, 0);
                    EmitPreparedTail(call with { Module = ErlangModuleNames.Module }, location);
                });
            }

            if (!hasExit)
            {
                return false;
            }

            // The unmatched tag still needs the complete argument for function_clause.
            // Select on the projection and read an exit reason only in its own block.
            EmitTupleArityGuard(0, width, failure);
            owner.EmitTuplePart(0, 0, 1);
            var labels = arms.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
            owner.EmitMembershipSelect(1, failure, arms.Keys.Select(tag => ((Term)tag, labels[tag])));
            foreach (var (tag, emit) in arms.Reverse())
            {
                Mark(labels[tag]);
                emit();
            }

            return true;
        }

        // Plan each disjoint tag before writing the shared projections. Retry
        // edges still need the incoming arguments until the last test succeeds.
        // Plan an entire width before emitting any instructions. Shared
        // tags can share the second field, but a failed guard still needs
        // the complete tuple in X0 for the next clause.
        private bool TryEmitBinaryColumn(Clause[] rows, int failure, List<Action> cold)
        {
            if (recursiveClosure is not null || rows[0].Patterns.Count != 1
                || rows.Length > 1 && rows[0].Patterns[0] is not Pattern.Tuple { Items.Count: 2 })
            {
                return false;
            }

            var plans = new SortedDictionary<Atom, (Action Emit, int Early)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in rows)
            {
                if (row.Patterns is not [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable key, ..] } tuple]
                    || !DistinctBindings(key) || !tuple.Items.Skip(2).All(p => IsEffectWildcard(p) || p is Pattern.Variable)
                    || !DistinctBindings(tuple.Items.Skip(1).OfType<Pattern.Variable>().Where(v => !IsWildcard(v)).ToArray()))
                {
                    return false;
                }

                var emit = ReadBinaryColumn(
                    row,
                    tuple,
                    key,
                    failure,
                    cold,
                    out int early
                );
                if (emit is null || !plans.TryAdd(tag, (emit, early)))
                {
                    return false;
                }
            }

            owner.EmitTuplePart(0, 0, 1);
            if (plans.Count == 1)
            {
                var (tag, plan) = plans.First();
                if (plan.Early != 0)
                {
                    owner.EmitTuplePart(0, plan.Early, 2);
                }

                owner.EmitAtomTest(1, tag.Name, failure);
                plan.Emit();

                return true;
            }

            owner.EmitTuplePart(0, 1, 2);
            var labels = plans.Reverse().ToDictionary(pair => pair.Key, _ => Label());
            owner.EmitMembershipSelect(1, failure, plans.Select(pair => ((Term)pair.Key, labels[pair.Key])));
            foreach (var (tag, plan) in plans.Reverse())
            {
                Mark(labels[tag]);
                plan.Emit();
            }

            return true;
        }

        private Action? ReadBinaryColumn(
            Clause row,
            Pattern.Tuple tuple,
            Pattern.Variable key,
            int failure,
            List<Action> cold,
            out int early
        )
        {
            early = 0;
            if (row.Guard is Expr.Binary
                {
                    Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable test,
                    Right: Expr.Literal { Value: Integer limit } bound
                } && test.Name == key.Name && ReadBound(bound, out long high))
            {
                Expr.Bits bits;
                bool withTail = false;
                if (row.Body is Expr.Bits single && tuple.Items.Count == 2)
                {
                    bits = single;
                    early = 1;
                }
                else if (row.Body is Expr.List { Tail: null, Items: [Expr.Bits prefix, Expr.Variable suffix] }
                    && tuple.Items is [_, _, Pattern.Variable rest] && !IsWildcard(rest) && suffix.Name == rest.Name)
                {
                    bits = prefix;
                    withTail = true;
                }
                else
                {
                    return null;
                }

                if (ReadFixedIntegerSegments(bits, key.Name) is not { } segments)
                {
                    return null;
                }

                return () =>
                {
                    int input = withTail ? 1 : 2;
                    if (withTail)
                    {
                        owner.EmitTuplePart(0, 1, input);
                    }
                    owner.Op(IsGreaterOrEqual, LabelTag, failure);
                    owner.LiteralOperand(limit);
                    owner.Operand(XRegisterTag, input);

                    // A numeric upper bound does not imply an integer. The
                    // segment conversion must still reject floating values.
                    EmitRangedConstruction(
                        bits,
                        segments,
                        input + 1,
                        withTail ? 1 : 0,
                        withTail ? 2 * ConsHeapWords : 0,
                        () => owner.EmitTypedRegister(input, NumberTypeBits, upper: high),
                        location
                    );
                    if (withTail)
                    {
                        owner.EmitTuplePart(0, 2, 0);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                    }
                    owner.instructions.WriteByte(Return);
                };
            }

            if (row.Guard is not null)
            {
                return null;
            }

            if (tuple.Items.Count == 2 && row.Body is Expr.List
                {
                    Tail: null, Items: [Expr.Bits literal,
                    Expr.Call { Arguments: [Expr.Variable xs] } collect]
                }
                && xs.Name == key.Name && BindActionCall(ref collect) && TryFoldSourceConstant(literal, out var bytes) && bytes is BitString)
            {
                early = 1;

                return () =>
                {
                    EmitFrameAllocation(3, 0);
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitBranchCall(collect, location);
                    EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    EmitBranchCons(() => owner.LiteralOperand(bytes), 0, 0);
                    owner.EmitFrameReturn(0);
                };
            }

            if (row.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable code, Value: var producer },
                Expr.List { Tail: null, Items: [Expr.Bits header, ..] } list]
                }
                || IsWildcard(code) || tuple.Items.OfType<Pattern.Variable>().Any(v => v.Name == code.Name)
                || ReadFixedIntegerSegments(header, code.Name) is not { } construction)
            {
                return null;
            }

            if (producer is Expr.Call { Arguments: [Expr.Variable arg] } convert && arg.Name == key.Name
                && DirectiveTarget(convert) is { } target && ReadBinaryIdentityRange(target) is { } range
                && tuple.Items is [_, _, Pattern.Variable data, ..] && !IsWildcard(data)
                && list.Items is [_, Expr.Variable value, ..] && value.Name == data.Name
                && TryFoldSourceConstant(new Expr.List(list.Items.Skip(2).ToArray(), null), out var tail))
            {
                early = 2;

                return () =>
                {
                    EmitFrameAllocation(3, 1);
                    SaveOutgoingX(2, 0);
                    owner.EmitTuplePart(0, 1, 0);
                    var at = EmitBranchCall(convert, location);
                    EmitRangedConstruction(
                        header,
                        construction,
                        1,
                        0,
                        2 * ConsHeapWords,
                        () => owner.EmitTypedRegister(
                            0,
                            IntegerTypeBits,
                            range.Low,
                            range.High
                        ),
                        at
                    );
                    owner.Op(PutList, YRegisterTag, 0);
                    owner.LiteralOperand(tail);
                    owner.Operand(XRegisterTag, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                    owner.EmitFrameReturn(1);
                };
            }

            return producer is Expr.Case { Value: Expr.Variable selector } choice && selector.Name == key.Name
                ? ReadSelectedBinary(
                    tuple,
                    choice,
                    header,
                    construction,
                    list,
                    cold
                ) : null;
        }

        private List<BinaryConstructionSegment>? ReadFixedIntegerSegments(Expr.Bits bits, string name)
        {
            if (bits.Segments is not [.., var last] || last.Value is not Expr.Variable input || input.Name != name
                || !ReadUnsignedWidth(last, out _) || bits.Segments.SkipLast(1).Any(s => !ReadUnsignedWidth(s, out _)
                    || s.Value is not Expr.Literal { Value: Integer }))
            {
                return null;
            }

            var segments = ReadBinaryConstruction(bits);

            return segments is [.., { Kind: BitSegmentTypes.Integer, Size: Expr.Literal { Value: Integer } }]
                && segments.Take(segments.Count - 1).All(s => s.Bytes is not null) ? segments : null;
        }

        private void EmitRangedConstruction(
            Expr.Bits bits,
            List<BinaryConstructionSegment> segments,
            int live,
            int destination,
            int heap,
            Action source,
            BeamSourceLocation previous
        )
        {
            owner.EmitArithmeticLine(bits.SourceLine, ref previous);
            owner.BeginBinaryConstruction(
                0,
                live,
                BinaryConstructionResultUnit(segments),
                destination,
                segments.Count,
                heap
            );
            foreach (var segment in segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    source();
                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }
            }
        }

        // Join the successful result intervals of a literal dispatch with a
        // bounded identity fallback. A missing key throws and has no value.
        private (long Low, long High)? ReadBinaryIdentityRange(FunctionDefinition target)
        {
            if (target.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable source, Clauses: [..,
                        { Patterns: [Pattern.Variable value], Guard: { } guard, Body: Expr.Variable returned }]
                    } choice
                }]
                || IsWildcard(input) || source.Name != input.Name || IsWildcard(value) || returned.Name != value.Name
                || PredicateConjuncts(guard).ToArray() is not [
                    Expr.Call type,
                    Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable first, Right: var minimum },
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable second, Right: var maximum }]
                || !IsTypeCheck(type, AutoImportNames.IsInteger, value.Name) || first.Name != value.Name || second.Name != value.Name
                || !ReadBound(minimum, out long low) || !ReadBound(maximum, out long high) || low > high)
            {
                return null;
            }

            foreach (var arm in choice.Clauses.SkipLast(1))
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal], Body: var result } || !ReadBound(result, out long number))
                {
                    return null;
                }

                low = Math.Min(low, number);
                high = Math.Max(high, number);
            }

            return (low, high);
        }

        private Action? ReadSelectedBinary(
            Pattern.Tuple tuple,
            Expr.Case choice,
            Expr.Bits header,
            List<BinaryConstructionSegment> construction,
            Expr.List list,
            List<Action> cold
        )
        {
            if (choice.Clauses.Count < 2 || list.Items is not [_, _, .., Expr.Call { Arguments: [Expr.Variable xs] } collect]
                || !BindActionCall(ref collect))
            {
                return null;
            }

            var table = new SortedDictionary<Atom, long>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var arm in choice.Clauses)
            {
                if (arm is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }] }
                    || !ReadBound(arm.Body, out long number) || !table.TryAdd(atom, number))
                {
                    return null;
                }
            }

            var inputs = tuple.Items.Select((pattern, index) => (pattern, index)).Skip(2)
                .Where(pair => pair.pattern is Pattern.Variable && !IsWildcard(pair.pattern))
                .ToDictionary(pair => ((Pattern.Variable)pair.pattern).Name, pair => pair.index);
            if (!inputs.TryGetValue(xs.Name, out int collection))
            {
                return null;
            }

            var fields = new SortedSet<int>();
            var parts = new List<(int Field, Term? Literal)>();
            foreach (var item in list.Items.Skip(1).SkipLast(1))
            {
                if (item is Expr.Variable v && inputs.TryGetValue(v.Name, out int field))
                {
                    fields.Add(field);
                    parts.Add((field, null));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    parts.Add((0, constant));
                }
                else
                {
                    return null;
                }
            }

            if (fields.Count < 2 || fields.Count >= FirstReservedXRegister)
            {
                return null;
            }

            return () =>
            {
                int fail = Label();
                var labels = table.Reverse().ToDictionary(pair => pair.Key, _ => Label());
                int join = Label();
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitMembershipSelect(1, fail, table.Select(pair => ((Term)pair.Key, labels[pair.Key])));
                foreach (var (tag, number) in table.Reverse())
                {
                    Mark(labels[tag]);
                    owner.EmitConstant(new Integer(number), 1);
                    if (tag != table.First().Key)
                    {
                        JumpTo(join);
                    }
                }

                Mark(join);
                EmitRangedConstruction(
                    header,
                    construction,
                    2,
                    1,
                    0,
                    () => owner.EmitTypedRegister(
                        1,
                        IntegerTypeBits,
                        table.Values.Min(),
                        table.Values.Max()
                    ),
                    location
                );
                EmitBranchFrame(2, 0);
                owner.EmitTuplePart(0, collection, 0);
                EmitBranchCall(collect, new BeamSourceLocation(header.PreprocessorFile ?? location.File, header.SourceLine));
                EmitOwnedRecordHeap(list.Items.Count * ConsHeapWords, 1);
                var registers = new Dictionary<int, int>();
                foreach (int field in fields)
                {
                    int register = registers.Count + 1;
                    owner.EmitTuplePart(
                        1,
                        field,
                        register,
                        YRegisterTag
                    );
                    registers.Add(field, register);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                foreach (var (field, constant) in parts.AsEnumerable().Reverse())
                {
                    if (constant is null)
                    {
                        EmitBranchCons(() => owner.Operand(XRegisterTag, registers[field]), 0, 0);
                    }
                    else
                    {
                        EmitBranchCons(() => owner.LiteralOperand(constant), 0, 0);
                    }
                }
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(2);
                cold.Add(() =>
                {
                    Mark(fail);
                    owner.EmitLine(new(choice.PreprocessorFile ?? location.File, choice.SourceLine));
                    owner.Op(CaseEnd, XRegisterTag, 1);
                });
            };
        }

        private bool TryEmitConstructorColumns(Clause[] rows, int failure, List<Action> cold)
        {
            if (rows.Length < 2 || rows.Any(row => row is not
                {
                    Guard: null, Patterns: [
                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom }, _, _, _] },
                Erlang.Pattern.Variable, Erlang.Pattern.Variable]
                }))
            {
                return false;
            }

            var plans = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(
                (a, b) => TermOrder.Compare(a, b, exact: true)));
            var demand = new HashSet<int>();
            foreach (var group in rows.GroupBy(row => (Atom)((Erlang.Pattern.Literal)((Erlang.Pattern.Tuple)row.Patterns[0]).Items[0]).Value))
            {
                var bucket = group.ToArray();
                var plan = ReadConstructorChain(bucket, failure) ?? ReadConvertedFields(bucket)
                    ?? ReadLiteralCrossProduct(bucket) ?? ReadSelectorJoin(bucket, cold);
                if (plan is null)
                {
                    return false;
                }

                plans.Add(group.Key, plan);
                foreach (var row in bucket)
                {
                    var fields = ((Erlang.Pattern.Tuple)row.Patterns[0]).Items;
                    for (int field = 1; field < fields.Count; field++)
                    {
                        if (!IsEffectWildcard(fields[field]))
                        {
                            demand.Add(field);
                        }
                    }
                }
            }

            if (plans.Count < 2 || demand.Count != 3)
            {
                return false;
            }

            var labels = plans.Reverse().ToDictionary(pair => pair.Key, _ => Label());
            for (int field = 0; field <= demand.Count; field++)
            {
                owner.EmitTuplePart(0, field, field + 3);
            }

            owner.EmitMembershipSelect(3, failure, plans.Select(pair => ((Term)pair.Key, labels[pair.Key])));
            foreach (var (tag, emit) in plans.Reverse())
            {
                Mark(labels[tag]);
                emit();
            }

            return true;
        }

        private Action? ReadConstructorChain(Clause[] rows, int failure)
        {
            if (rows is not [var row] || row.Patterns[0] is not Erlang.Pattern.Tuple tuple)
            {
                return null;
            }

            var tests = new List<(int Field, Atom Tag, int Width)>();
            var fields = tuple.Items.ToArray();
            for (int i = 1; i < fields.Length; i++)
            {
                if (fields[i] is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var bound, out var shape)
                        || shape is not Erlang.Pattern.Tuple nested || !HasTupleTag(nested, out var tag)
                        || !nested.Items.Skip(1).All(IsEffectWildcard) || IsWildcard(bound))
                    {
                        return null;
                    }

                    tests.Add((i, tag, nested.Items.Count));
                    fields[i] = bound;
                }
            }

            var simple = row with { Patterns = [new Erlang.Pattern.Tuple(fields), .. row.Patterns.Skip(1)] };
            if (ReadProductChain(simple) is not { Test: null } chain)
            {
                return null;
            }

            return () =>
            {
                foreach (var test in tests)
                {
                    owner.EmitRecordTest(
                        failure,
                        XRegisterTag,
                        test.Field + 3,
                        test.Tag,
                        test.Width
                    );
                }

                EmitProductChain(chain, new Dictionary<int, int> { [1] = 4, [2] = 5, [3] = 6 }, 7);
            };
        }

        private static bool IsEmptyColumn(Erlang.Pattern field) =>
            field is Erlang.Pattern.Literal { Value: Nil } or Erlang.Pattern.List { Items: [], Tail: null };

        private static bool HasFreeProductContext(Clause row)
        {
            var names = ((Erlang.Pattern.Tuple)row.Patterns[0]).Items.Concat(row.Patterns.Skip(1))
                .OfType<Erlang.Pattern.Variable>().Where(variable => !IsWildcard(variable)).ToArray();

            return DistinctBindings(names);
        }

        private void EmitAttributeCell(
            Atom key,
            int kind,
            int source,
            int destination,
            bool last
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 2, destination);
            owner.LiteralOperand(key);
            owner.Operand(kind, source);
            EmitBranchCons(() => owner.Operand(XRegisterTag, destination), last ? null : 0, 0);
        }

        private void EmitAttributeReturn(Atom result, Atom[] keys)
        {
            int kept = keys.Length - 1;
            EmitOwnedRecordHeap(4 + keys.Length * (3 + ConsHeapWords), 1);
            EmitAttributeCell(
                keys[kept],
                XRegisterTag,
                0,
                0,
                true
            );
            for (int i = kept - 1; i >= 0; i--)
            {
                EmitAttributeCell(
                    keys[i],
                    YRegisterTag,
                    i,
                    1,
                    false
                );
            }

            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(result);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.EmitFrameReturn(kept);
        }

        // Each unary call consumes the next saved input and leaves its
        // predecessor in that very slot. No output cons is live over a call.
        private Action? ReadConvertedFields(Clause[] rows)
        {
            var branches = new List<Action>();
            for (int r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                if (!HasFreeProductContext(row) || row.Patterns[0] is not Erlang.Pattern.Tuple tuple
                    || row.Body is not Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom result },
                        Expr.List { Tail: null } attributes, var empty]
                    } || !IsNilExpression(empty)
                    || attributes.Items.Count is < 1 or > 3)
                {
                    return null;
                }

                var keys = new List<Atom>();
                var calls = new List<Expr.Call>();
                var separator = new List<Term>();
                int start = tuple.Items.Count - attributes.Items.Count;

                bool AddCall(Expr expression)
                {
                    if (expression is not Expr.Call { Arguments: [Expr.Variable value] } call || !BindActionCall(ref call)
                        || tuple.Items[start + calls.Count] is not Erlang.Pattern.Variable field || IsWildcard(field)
                        || field.Name != value.Name)
                    {
                        return false;
                    }

                    calls.Add(call);

                    return true;
                }

                foreach (var item in attributes.Items)
                {
                    if (item is not Expr.Tuple { Items: [Expr.Literal { Value: Atom name }, var expression] })
                    {
                        return null;
                    }

                    keys.Add(name);
                    if (attributes.Items.Count == 1 && expression is Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: var left, Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: var right }
                        } append)
                    {
                        start--;
                        if (!AddCall(left) || !AddCall(right) || !AttributeLiteral.TryNormalizeConstant(prefix, out var literal))
                        {
                            return null;
                        }

                        while (literal is Cons cons)
                        {
                            separator.Add(cons.Head);
                            literal = cons.Tail;
                        }

                        if (literal is not Nil || separator.Count == 0)
                        {
                            return null;
                        }

                        calls.Add(new Expr.Call(ErlangModuleNames.Module, ErlangOperators.Append, [left, append.Right])
                        { SourceLine = append.SourceLine, PreprocessorFile = append.PreprocessorFile });
                    }
                    else if (!AddCall(expression))
                    {
                        return null;
                    }
                }

                bool retry = r + 1 != rows.Length;
                if (retry && (start < 2 || !IsEmptyColumn(tuple.Items[start - 1]))
                    || !tuple.Items.Skip(1).Take(start - (retry ? 2 : 1)).All(IsEffectWildcard))
                {
                    return null;
                }

                branches.Add(() =>
                {
                    int next = retry ? Label() : 0;
                    if (retry)
                    {
                        owner.EmitNilTest(XRegisterTag, start + 2, next);
                    }

                    int saved = tuple.Items.Count - start - 1;
                    EmitFrameAllocation(7, saved);
                    for (int i = 0; i < saved; i++)
                    {
                        SaveOutgoingX(start + 4 + i, i);
                    }

                    owner.MoveToX0(XRegisterTag, start + 3);
                    var at = EmitBranchCall(calls[0], location);
                    for (int i = 0; i < saved; i++)
                    {
                        owner.Op(Swap, YRegisterTag, i);
                        owner.Operand(XRegisterTag, 0);
                        at = EmitBranchCall(calls[i + 1], at);
                    }

                    if (separator.Count != 0)
                    {
                        EmitOwnedRecordHeap(separator.Count * ConsHeapWords, 1);
                        for (int i = separator.Count - 1; i >= 0; i--)
                        {
                            EmitBranchCons(() => owner.LiteralOperand(separator[i]), 0, i == 0 ? 1 : 0);
                        }

                        ReloadOutgoingY(0, 0);
                        EmitRangeTrim(1, 0);
                        EmitBranchCall(calls[^1], at);
                    }

                    EmitAttributeReturn(result, keys.ToArray());
                    if (retry)
                    {
                        Mark(next);
                    }
                });
            }

            return () => branches.ForEach(emit => emit());
        }

        // Factor the repeated column of a two-literal decision. Failure
        // of the second test skips the remaining arm for that same literal.
        private Action? ReadLiteralCrossProduct(Clause[] rows)
        {
            if (rows is not [var corner, var left, var right, var both]
                || rows.Any(row => !HasFreeProductContext(row) || !IsEffectWildcard(((Erlang.Pattern.Tuple)row.Patterns[0]).Items[1]))
                || corner.Patterns[0] is not Erlang.Pattern.Tuple
                {
                    Items: [_, _, Erlang.Pattern.Literal { Value: Integer x },
                    Erlang.Pattern.Literal { Value: Integer y }]
                }
                || left.Patterns[0] is not Erlang.Pattern.Tuple { Items: [_, _, Erlang.Pattern.Variable a, Erlang.Pattern.Literal y2] }
                || right.Patterns[0] is not Erlang.Pattern.Tuple { Items: [_, _, Erlang.Pattern.Literal x2, Erlang.Pattern.Variable b] }
                || both.Patterns[0] is not Erlang.Pattern.Tuple { Items: [_, _, Erlang.Pattern.Variable c, Erlang.Pattern.Variable d] }
                || !x.Equals(x2.Value) || !y.Equals(y2.Value) || !TryFoldSourceConstant(corner.Body, out var output))
            {
                return null;
            }

            Action? ReadCall(Clause row, params (Erlang.Pattern.Variable Variable, int Register)[] args)
            {
                if (row.Body is not Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom result },
                    Expr.List
                        {
                            Tail: null, Items: [Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom key },
                        Expr.Call { Arguments: [var constant, Expr.List { Tail: null } list] } call]
                            }]
                        }, var empty]
                    }
                    || !IsNilExpression(empty) || !TryFoldSourceConstant(constant, out var literal)
                    || !BindActionCall(ref call) || args.Any(arg => IsWildcard(arg.Variable))
                    || !MatchesVariables(list.Items, args.Select(arg => arg.Variable).ToArray()))
                {
                    return null;
                }

                return () =>
                {
                    EmitFrameAllocation(args.Max(arg => arg.Register) + 1, 0, ConsHeapWords * args.Length);
                    for (int i = args.Length - 1; i >= 0; i--)
                    {
                        EmitBranchCons(() => owner.Operand(XRegisterTag, args[i].Register),
                            i == args.Length - 1 ? null : 0, i == 0 ? 1 : 0);
                    }

                    owner.EmitConstant(literal, 0);
                    EmitBranchCall(call, location);
                    EmitAttributeReturn(result, [key]);
                };
            }

            if (ReadCall(left, (a, 5)) is not { } first || ReadCall(right, (b, 6)) is not { } second
                || ReadCall(both, (c, 5), (d, 6)) is not { } last)
            {
                return null;
            }

            void Test(int register, Term literal, int fail)
            {
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(literal);
            }

            return () =>
            {
                int one = Label();
                int two = Label();
                int end = Label();
                Test(5, x, one);
                Test(6, y, two);
                owner.EmitConstant(output, 0);
                owner.instructions.WriteByte(Return);
                Mark(one);
                Test(6, y, two);
                first();
                Mark(two);
                Test(5, x, end);
                second();
                Mark(end);
                last();
            };
        }

        private sealed record CheckedPairProduct(
            Expr.Call Producer,
            Expr.Call Consumer,
            Expr.RecordUpdate? Update,
            Atom[] Keys
        );

        private CheckedPairProduct? ReadCheckedPairProduct(
            Expr body,
            Erlang.Pattern.Variable value,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable[] scope
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                        Value: Expr.Call { Arguments: [var first, Expr.Variable env] } producer
                    },
                Expr.List
                    {
                        Tail: null, Items: [
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom ka }, Expr.Variable x] },
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom kb }, Expr.Variable y] },
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom kc }, Expr.Call { Arguments: [var second, Expr.Variable next] } consumer] }]
                    }]
                }
                || !DistinctBindings([.. scope, a, b]) || x.Name != a.Name || y.Name != b.Name
                || env.Name != context.Name || next.Name != context.Name
                || !BindActionCall(ref producer) || !BindActionCall(ref consumer))
            {
                return null;
            }

            Expr.RecordUpdate? update = null;
            if (first is Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Value: Expr.Literal { Value: Atom atom } } field] } edit)
            {
                if (second is not Expr.RecordUpdate { Value: Expr.Variable again, Fields: [{ Value: Expr.Literal other } change] } copy
                    || source.Name != value.Name || again.Name != source.Name || copy.Name != edit.Name || copy.Arity != edit.Arity
                    || field.Index != change.Index || !atom.Equals(other.Value))
                {
                    return null;
                }

                update = edit;
            }
            else if (first is not Expr.Variable input || second is not Expr.Variable same
                || input.Name != value.Name || same.Name != value.Name)
            {
                return null;
            }

            return new CheckedPairProduct(
                producer,
                consumer,
                update,
                [ka, kb, kc]
            );
        }

        // Retain a pair of selectors individually. Materialize the scrutinee
        // only on the unmatched edge. Neither a false result nor an unknown
        // atom justifies skipping the effect that supplies the second column.
        private Action? ReadSelectorJoin(Clause[] rows, List<Action> cold)
        {
            if (rows is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [_, var skip, Erlang.Pattern.Variable value, Erlang.Pattern.Variable list] },
                    Erlang.Pattern.Variable context, Erlang.Pattern.Variable options],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable flag, Value: Expr.Case
                            {
                                Value: Expr.Variable input, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple pattern], Body: Expr.Sequence
                                    {
                                        Items: [
                                Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable count, Value: Expr.Call
                                            {
                                                Function: AutoImportNames.Length, Arguments: [Expr.Variable xs]
                                            } length
                                        },
                                Expr.Call predicate]
                                    }
                                },
                                { Guard: null, Patterns: [var any], Body: Expr.Literal { Value: Atom otherwise } }]
                            }
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable joined, Value: Expr.Case
                            {
                                Value: Expr.Tuple
                                {
                                    Items: [Expr.Variable selector, Expr.Call
                                    {
                                        Arguments: [Expr.Literal key, Expr.Variable opts, Expr.Literal initial]
                                    } lookup]
                                },
                                Clauses: [var omit, var positive, var negative]
                            }
                        },
                    Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom result }, Expr.Variable answer,
                        Expr.List
                            {
                                Items: [Expr.Call head], Tail: Expr.Call
                                {
                                    Arguments: [Expr.FunctionReference reference, Expr.Variable rest, Expr.Variable env, Expr.Variable settings]
                                } tail
                            }]
                        }]
                    }
                }]
                || !IsEffectWildcard(skip) || !IsEffectWildcard(any) || !HasTupleTag(pattern, out var tag)
                || pattern.Items is not [_, .., var nil, Erlang.Pattern.Variable name]
                || !pattern.Items.Skip(1).SkipLast(2).All(IsEffectWildcard) || !IsEmptyColumn(nil)
                || input.Name != value.Name || xs.Name != list.Name || !owner.ResolvesErlangBif(length)
                || !MatchesVariables(predicate.Arguments, name, count) || !BindActionCall(ref predicate)
                || selector.Name != flag.Name || opts.Name != options.Name || !BindActionCall(ref lookup)
                || answer.Name != joined.Name || !MatchesVariables(
                    head.Arguments,
                    value,
                    context,
                    options
                )
                || !BindActionCall(ref head) || !BindActionCall(ref tail) || rest.Name != list.Name
                || env.Name != context.Name || settings.Name != options.Name
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry))
            {
                return null;
            }

            Erlang.Pattern.Variable[] scope = [value, list, context, options, flag, joined, name, count];
            if (!DistinctBindings(scope)
                || omit is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }]
                    }]
                }
                || !IsNilExpression(omit.Body)
                || positive is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }]
                    }]
                }
                || negative is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }, var ignored]
                    }]
                }
                || !IsEffectWildcard(ignored)
                || ReadCheckedPairProduct(
                    positive.Body,
                    value,
                    context,
                    scope
                ) is not { } yes
                || ReadCheckedPairProduct(
                    negative.Body,
                    value,
                    context,
                    scope
                ) is not { } no)
            {
                return null;
            }

            return () =>
            {
                int fallback = Label();
                int ready = Label();
                int decide = Label();
                int take = Label();
                int empty = Label();
                int other = Label();
                int done = Label();
                int failed = Label();
                EmitFrameAllocation(7, 5);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(5, 1);
                SaveOutgoingX(6, 2);
                SaveOutgoingX(2, 3);
                SaveOutgoingX(1, 4);
                owner.EmitRecordTest(
                    fallback,
                    XRegisterTag,
                    5,
                    tag,
                    pattern.Items.Count
                );
                owner.EmitTuplePart(5, pattern.Items.Count - 2, 0);
                owner.EmitNilTest(XRegisterTag, 0, fallback);
                owner.EmitCallLine(length, location);
                EmitReductionLength(
                    0,
                    7,
                    6,
                    1
                );
                owner.EmitTuplePart(5, pattern.Items.Count - 1, 0);
                EmitBranchCall(predicate, CallLocation(length, location));
                SaveOutgoingX(0, 0);
                owner.Op(Jump, LabelTag, ready);
                Mark(fallback);
                owner.EmitConstant(otherwise, 0, YRegisterTag);
                Mark(ready);
                ReloadOutgoingY(3, 1);
                owner.EmitConstant(initial.Value, 2);
                owner.EmitConstant(key.Value, 0);
                var at = EmitBranchCall(lookup, location);
                owner.Op(SelectValue, YRegisterTag, 0);
                owner.Operand(LabelTag, failed);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False));
                owner.Operand(LabelTag, other);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                owner.Operand(LabelTag, decide);
                Mark(decide);
                EmitBooleanSelector(take, empty, failed);
                EmitCheckedPairProduct(yes, at, cold);
                owner.Op(Jump, LabelTag, done);
                Mark(empty);
                owner.EmitConstant(Nil.Value, 0, YRegisterTag);
                owner.Op(Jump, LabelTag, done);
                Mark(other);
                EmitCheckedPairProduct(no, at, cold);
                Mark(done);
                EmitJoinedProductTail(
                    result,
                    head,
                    tail,
                    reference,
                    entry
                );
                cold.Add(() =>
                {
                    Mark(failed);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitLine(at);
                    owner.Op(CaseEnd, XRegisterTag, 0);
                });
            };
        }

        private void EmitCheckedPairProduct(CheckedPairProduct plan, BeamSourceLocation at, List<Action> cold)
        {
            int mismatch = Label();
            int bad = Label();
            if (plan.Update is { } edit)
            {
                owner.EmitRecordTest(
                    bad,
                    YRegisterTag,
                    1,
                    Term.A(edit.Name),
                    edit.Arity
                );
            }

            void Prepare(bool first)
            {
                if (plan.Update is { } update)
                {
                    var field = update.Fields[0];
                    EmitOwnedRecordHeap(update.Arity + 1, 0);
                    EmitOwnedRecordUpdate(
                        update.Arity,
                        YRegisterTag,
                        1,
                        0,
                        [(field.Index, XRegisterTag, 0, ((Expr.Literal)field.Value).Value)]
                    );
                }

                ReloadOutgoingY(4, 1);
                if (first)
                {
                    owner.EmitSlotKills([0]);
                }

                if (plan.Update is null)
                {
                    ReloadOutgoingY(1, 0);
                }
            }

            Prepare(true);
            var produced = EmitBranchCall(plan.Producer, at);
            SaveOutgoingX(0, 0);
            EmitTupleArityGuard(0, 2, mismatch);
            Prepare(false);
            EmitBranchCall(plan.Consumer, produced);
            EmitOwnedRecordHeap(plan.Keys.Length * (3 + ConsHeapWords), 1);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                2,
                YRegisterTag
            );
            EmitAttributeCell(
                plan.Keys[2],
                XRegisterTag,
                0,
                0,
                true
            );
            EmitAttributeCell(
                plan.Keys[1],
                XRegisterTag,
                2,
                2,
                false
            );
            EmitAttributeCell(
                plan.Keys[0],
                XRegisterTag,
                1,
                1,
                false
            );
            SaveOutgoingX(0, 0);
            cold.Add(() =>
            {
                Mark(mismatch);
                owner.EmitLine(produced);
                owner.Op(BadMatch, XRegisterTag, 0);
                if (plan.Update is not null)
                {
                    Mark(bad);
                    owner.Op(BadRecord, YRegisterTag, 1);
                }
            });
        }

        private void EmitJoinedProductTail(
            Atom result,
            Expr.Call head,
            Expr.Call tail,
            Expr.FunctionReference reference,
            int entry
        )
        {
            // The join value outlives both calls. Fill the hole left by
            // the final use of the first input before shrinking the frame.
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 4);
            var at = EmitBranchCall(head, location);
            owner.EmitClosureAllocation(0, 1, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, 1);
            ReloadOutgoingY(1, 4);
            ReloadOutgoingY(3, 2);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(2, 3);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            EmitBranchCall(tail, at);
            EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(result);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
        }

        private bool TryEmitGroupedTupleEntry(FunctionDefinition function, int functionInfo)
        {
            if (function.Arity == 0 || function.Clauses.Count < 2)
            {
                return false;
            }

            Clause? fallback = function.Clauses[^1] is { Guard: null } last && HasUnconditionalParameters(last)
                ? last : null;
            var tupleClauses = fallback is null ? function.Clauses : function.Clauses.SkipLast(1).ToArray();
            int input = Enumerable.Range(0, function.Arity).FirstOrDefault(index =>
                tupleClauses.All(clause => EntryShape(clause.Patterns[index]) is Pattern.Tuple), -1);
            (Atom Key, Clause Clause)[] atomArms = [];
            if (input < 0)
            {
                if (ReadGroupedMixedEntry(function, fallback, functionInfo) is not { } mixed)
                {
                    return false;
                }

                input = 0;
                tupleClauses = mixed.Tuples;
                atomArms = mixed.Atoms;
            }

            // Core partitions the common leading literal before the tuple column.
            Atom? prefix = input == 1 && tupleClauses[0].Patterns[0] is Pattern.Literal { Value: Atom leading }
                && tupleClauses.All(clause => clause.Patterns[0] is Pattern.Literal { Value: Atom value } && leading.Equals(value))
                ? leading : null;
            if (prefix is not null)
            {
                tupleClauses = tupleClauses.Select(clause =>
                    clause with { Patterns = [new Pattern.Any(), .. clause.Patterns.Skip(1)] }).ToArray();
            }

            var groups = tupleClauses
                .GroupBy(clause => ((Pattern.Tuple)EntryShape(clause.Patterns[input])).Items.Count)
                .OrderBy(group => group.Key).ToArray();
            if (groups.Length < 2)
            {
                return fallback is null && atomArms.Length == 0 && TryEmitTaggedExitColumn(function, functionInfo);
            }

            if (input == 0 && atomArms.Length == 0 && (TryEmitGroupedTupleProjections(
                function,
                groups,
                fallback,
                functionInfo
            )
                || fallback is not null && TryEmitTupleGroupsWithDynamicCase(groups, fallback)))
            {
                return true;
            }

            bool useEntryScratch = fallback is not null || input != 0;
            var cases = new (int Arity, int Label)[groups.Length];
            for (int index = groups.Length - 1; index >= 0; index--)
            {
                cases[index] = (groups[index].Key, Label());
            }

            int noMatch = fallback is null ? functionInfo : Label();
            int? nonTuple = atomArms.Length == 0 ? null : Label();
            if (prefix is not null)
            {
                owner.Op(ExactEqualTest, LabelTag, noMatch);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(prefix);
            }

            int projectedBits = function.Arity == 1 && CanEmitClosedTryTuple(function) && fallback is null && atomArms.Length == 0
                && function.Clauses.All(row => row is { Guard: null, Patterns: [Erlang.Pattern.Tuple], Body: Expr.Variable })
                ? owner.ReadProjectedArgumentType((function.Name, function.Arity), input) : 0;
            if (projectedBits == TupleTypeBits)
            {
                owner.EmitKnownTupleArities(noMatch, cases, input);
            }
            else
            {
                owner.EmitTupleArityDispatch(
                    noMatch,
                    cases,
                    input,
                    typeFailure: nonTuple,
                    selectorType: (projectedBits & TupleTypeBits) != 0 ? projectedBits : 0
                );
            }

            int argumentBase = nextSlot;
            int[] arguments = Enumerable.Range(0, function.Arity).Select(_ => Slot()).ToArray();
            int clauseBase = nextSlot;
            int? failed = null;
            int functionFrame = frameSize;
            int functionPeak = peakSlot;
            var frames = new Dictionary<int, int>();
            var deferredFailures = new List<(int Label, BeamSourceLocation? Location)>();
            var recordFailures = new List<(int Label, BeamSourceLocation Location)>();
            var checkedEffectExits = new List<CheckedRecordEffectExits>();
            var productFailures = new List<Action>();
            var tupleMatchFailures = new List<(int Label, BeamSourceLocation Location)>();
            int nextNestedFrameKey = TupleFallbackFrame - 1;
            for (int groupIndex = groups.Length - 1; groupIndex >= 0; groupIndex--)
            {
                Mark(cases[groupIndex].Label);
                var group = groups[groupIndex];
                var clauses = group.ToArray();
                peakSlot = argumentBase;
                frameSize = plannedTupleFrames?.GetValueOrDefault(group.Key, functionFrame) ?? functionFrame;
                if (argumentBase == 0 && clauses is [var stateArm] && TryEmitDeferredRecordFields(
                    stateArm,
                    input,
                    noMatch,
                    deferredFailures
                ))
                {
                    frames.Add(group.Key, peakSlot);
                    continue;
                }

                if (argumentBase == 0 && clauses is [var checkedArm]
                    && (TryEmitDeferredArityCall(checkedArm, noMatch)
                        || TryEmitCheckedTaggedEntryEffect(checkedArm, input, noMatch)))
                {
                    frames.Add(group.Key, peakSlot);
                    functionPeak = Math.Max(functionPeak, peakSlot);
                    continue;
                }

                if (argumentBase == 0 && input == 0 && CanUseEntryTypeFacts() && (TryEmitBinaryColumn(clauses, noMatch, productFailures)
                        || TryEmitConstructorColumns(clauses, noMatch, productFailures)))
                {
                    frames.Add(group.Key, peakSlot);
                    functionPeak = Math.Max(functionPeak, peakSlot);
                    continue;
                }

                if (argumentBase == 0 && TryEmitTerminalTupleBuckets(
                    clauses,
                    input,
                    noMatch,
                    out Clause[] residual
                ))
                {
                    if (residual.Length == 0)
                    {
                        frames.Add(group.Key, peakSlot);
                        functionPeak = Math.Max(functionPeak, peakSlot);
                        continue;
                    }

                    clauses = residual;
                }

                if (clauses is [var checkedTuple] && TryEmitGroupedTupleNilCase(
                    checkedTuple,
                    input,
                    noMatch
                ))
                {
                    frames.Add(group.Key, peakSlot);
                    functionPeak = Math.Max(functionPeak, peakSlot);
                    continue;
                }

                if (clauses is [var single] && (TryEmitGroupedRecordFieldGuardReturn(single, input, noMatch)
                    || useEntryScratch && TryEmitTupleMapEntry(
                        single,
                        input,
                        noMatch,
                        argumentBase
                    ) || TryEmitTupleEntryWithRegisterFields(
                        single,
                        noMatch,
                        argumentBase,
                        groupedInput: useEntryScratch ? input : null
                    )))
                {
                    frames.Add(group.Key, peakSlot);
                    functionPeak = Math.Max(functionPeak, peakSlot);
                    continue;
                }

                if (clauses is [var recordCarrier] && TryEmitGroupedRecordCarrierEntry(
                    recordCarrier,
                    input,
                    noMatch,
                    argumentBase
                ))
                {
                    frames.Add(group.Key, peakSlot);
                    functionPeak = Math.Max(functionPeak, peakSlot);
                    continue;
                }

                if (argumentBase == 0 && TryEmitSharedTaggedConsEntry(
                    clauses,
                    input,
                    fallback,
                    noMatch
                ))
                {
                    frames.Add(group.Key, peakSlot);
                    functionPeak = Math.Max(functionPeak, peakSlot);
                    continue;
                }

                if (argumentBase == 0 && (TryEmitFlatTaggedTupleGroup(
                    clauses,
                    input,
                    noMatch,
                    frames,
                    recordFailures,
                    ref nextNestedFrameKey
                ) || TryEmitNestedTupleGroup(
                    clauses,
                    input,
                    noMatch,
                    frames,
                    recordFailures,
                    ref nextNestedFrameKey
                ) || TryEmitCheckedPeerTagGroup(
                    clauses,
                    input,
                    noMatch,
                    fallback,
                    frames,
                    ref nextNestedFrameKey
                ) || TryEmitRepeatedCheckedPeerTags(
                    clauses,
                    input,
                    noMatch,
                    fallback,
                    frames,
                    ref nextNestedFrameKey
                ) || !owner.IsDeclaredNative((function.Name, function.Arity)) && TryEmitTaggedStateTupleGroup(
                    clauses,
                    input,
                    noMatch,
                    frames,
                    recordFailures,
                    ref nextNestedFrameKey
                )))
                {
                    owner.nestedEntryLabelOrder.Add((function.Name, function.Arity));
                    functionPeak = Math.Max(functionPeak, peakSlot);
                    nextSlot = clauseBase;
                    continue;
                }

                if (argumentBase == 0 && !owner.IsDeclaredNative((function.Name, function.Arity))
                    && TryPartitionTaggedStateBuckets(
                        clauses,
                        input,
                        noMatch,
                        frames,
                        recordFailures,
                        checkedEffectExits,
                        tupleMatchFailures,
                        ref nextNestedFrameKey
                    ) is { } unpartitioned)
                {
                    owner.nestedEntryLabelOrder.Add((function.Name, function.Arity));
                    functionPeak = Math.Max(functionPeak, peakSlot);
                    nextSlot = clauseBase;
                    if (unpartitioned.Length == 0)
                    {
                        continue;
                    }

                    clauses = unpartitioned;
                }

                peakSlot = clauseBase;
                frameSize = plannedTupleFrames?.GetValueOrDefault(SharedTupleFrame, functionFrame) ?? functionFrame;
                failed ??= Label();
                EmitFrameAllocation(function.Arity, frameSize);
                EmitFrameInitialization(clauseBase - argumentBase, frameSize);
                for (int index = 0; index < arguments.Length; index++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        index,
                        YRegisterTag,
                        arguments[index]
                    );
                }

                // The mixed entry's tuple paths share emitted frames, but not matched values.
                bool rememberRecords = atomArms.Length != 0;
                var previousRecords = checkedRecordBindings;
                for (int clauseIndex = 0; clauseIndex < clauses.Length; clauseIndex++)
                {
                    Clause clause = clauses[clauseIndex];
                    int failure = clauseIndex == clauses.Length - 1 ? failed.Value : Label();
                    nextSlot = clauseBase;
                    variables = new(StringComparer.Ordinal);
                    if (rememberRecords)
                    {
                        checkedRecordBindings = new(StringComparer.Ordinal);
                    }

                    for (int index = 0; index < arguments.Length; index++)
                    {
                        Pattern(
                            clause.Patterns[index],
                            arguments[index],
                            failure,
                            checkedShape: index == input ? EntryShape(clause.Patterns[index]) : null,
                            checkedTupleTag: false,
                            entryPatternScratch: useEntryScratch
                        );
                    }

                    Guard(clause.Guard, failure, formAtomSelection: false);
                    if (rememberRecords)
                    {
                        foreach (Pattern pattern in clause.Patterns)
                        {
                            RememberEntryPatternRecords(pattern, includeLists: true);
                        }
                    }

                    if (!TailLocal(clause.Body))
                    {
                        Expression(clause.Body);
                        owner.EmitFrameReturn(frameSize);
                    }

                    if (rememberRecords)
                    {
                        checkedRecordBindings = previousRecords;
                    }

                    if (failure != failed)
                    {
                        Mark(failure);
                    }
                }

                frames[SharedTupleFrame] = Math.Max(frames.GetValueOrDefault(SharedTupleFrame), peakSlot);
                functionPeak = Math.Max(functionPeak, peakSlot);
            }

            TupleFrames = frames;
            peakSlot = functionPeak;
            frameSize = functionFrame;
            if (failed is int failureLabel)
            {
                Mark(failureLabel);
                for (int index = 0; index < arguments.Length; index++)
                {
                    Load(arguments[index], index);
                }

                owner.Op(
                    Deallocate,
                    BeamWire.UnsignedTag,
                    plannedTupleFrames?.GetValueOrDefault(SharedTupleFrame, functionFrame) ?? functionFrame
                );
                if (fallback is null || nonTuple.HasValue)
                {
                    JumpTo(noMatch);
                }
            }

            var atomFailures = new List<EntryEffectFailure>();
            if (nonTuple is int atomEntry)
            {
                EmitAtoms(atomEntry);
            }

            if (fallback is not null)
            {
                Mark(noMatch);
                EmitGroupedTupleFallback(fallback, frames);
            }

            foreach (var (label, at) in deferredFailures)
            {
                EmitBooleanCaseFailure(label, at);
            }

            // The short record-error exits follow the ordinary entry arms in beam_jump.
            foreach (var (label, at) in recordFailures)
            {
                EmitCheckedResultRecordFailure(label, at);
            }

            foreach (var exits in checkedEffectExits)
            {
                EmitCheckedRecordEffectExits(exits);
            }

            foreach (var emit in productFailures)
            {
                emit();
            }

            EmitRegisterTupleMatchFailures(tupleMatchFailures);
            foreach (var failure in atomFailures)
            {
                Mark(failure.Label);
                if (failure.Line is { } line)
                {
                    owner.EmitLine(line);
                }

                owner.Op(CaseEnd, XRegisterTag, failure.Register);
            }

            return true;

            void EmitAtoms(int atomEntry)
            {
                Mark(atomEntry);
                int[] labels = atomArms.Length == 1 ? [] : atomArms.Select(_ => Label()).Reverse().ToArray();
                if (labels.Length == 0)
                {
                    owner.Op(ExactEqualTest, LabelTag, noMatch);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(atomArms[0].Key);
                }
                else
                {
                    owner.EmitMembershipSelect(0, noMatch,
                        atomArms.Select((arm, index) => ((Term)arm.Key, labels[index])));
                }

                var context = new SharedNestedEntryContext(
                    null,
                    null,
                    noMatch,
                    Failures: atomFailures,
                    CheckedAtomArgument: 0,
                    AllowConsTupleField: true
                );
                var originalVariables = variables;
                for (int index = atomArms.Length - 1; index >= 0; index--)
                {
                    if (labels.Length != 0)
                    {
                        Mark(labels[index]);
                    }

                    int frameKey = nextNestedFrameKey--;
                    Clause clause = atomArms[index].Clause;
                    var checkedClause = OmitGroupedEntryAtom(clause);
                    if (HasUnconditionalParameters(checkedClause))
                    {
                        EmitGroupedTupleFallback(checkedClause, frames, frameKey);
                        continue;
                    }

                    int previousSlot = nextSlot;
                    int previousPeak = peakSlot;
                    nextSlot = argumentBase;
                    peakSlot = argumentBase;
                    variables = new(originalVariables, StringComparer.Ordinal);
                    frameSize = plannedTupleFrames?.GetValueOrDefault(frameKey, functionFrame) ?? functionFrame;
                    TryEmitPlannedTupleEntry(clause, noMatch, sharedEntry: context);
                    frames.Add(frameKey, peakSlot);
                    peakSlot = Math.Max(previousPeak, peakSlot);
                    nextSlot = previousSlot;
                    frameSize = functionFrame;
                    variables = originalVariables;
                }
            }
        }

        private (Clause[] Tuples, (Atom Key, Clause Clause)[] Atoms)? ReadGroupedMixedEntry(
            FunctionDefinition function,
            Clause? fallback,
            int failure
        )
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || !CanGroupMixedEntryBodies(function, allowBoundCallback: fallback is null))
            {
                return null;
            }

            var context = new SharedNestedEntryContext(
                null,
                null,
                failure,
                CheckedAtomArgument: 0,
                AllowConsTupleField: true
            );
            var arities = new HashSet<int>();
            var keys = new HashSet<Atom>();
            var tuples = new List<Clause>();
            var atoms = new List<(Atom Key, Clause Clause)>();
            foreach (Clause clause in function.Clauses.SkipLast(fallback is null ? 0 : 1))
            {
                if (EntryShape(clause.Patterns[0]) is Pattern.Tuple tuple && HasTupleTag(tuple, out _))
                {
                    arities.Add(tuple.Items.Count);
                    tuples.Add(clause);
                    continue;
                }

                if (clause is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }, ..] }
                    || !keys.Add(key)
                    || !HasUnconditionalParameters(OmitGroupedEntryAtom(clause))
                        && !TryEmitPlannedTupleEntry(
                            clause,
                            failure,
                            validateOnly: true,
                            sharedEntry: context
                        ))
                {
                    return null;
                }

                atoms.Add((key, clause));
            }

            return arities.Count >= (fallback is null ? 2 : 3) && atoms.Count > 0
                ? (tuples.ToArray(), atoms.OrderBy(arm => arm.Key, Comparer<Atom>.Create(CompareAtoms)).ToArray())
                : null;
        }

        private bool CanGroupMixedEntryBodies(FunctionDefinition function, bool allowBoundCallback)
        {
            Expr.Fun? closure = null;
            Clause? callbackOwner = null;
            foreach (Clause clause in function.Clauses)
            {
                foreach (Expr expression in LocalFunctionEntries.Walk(clause.Body))
                {
                    if (expression is Expr.Try or Expr.Receive or Expr.Catch or Expr.Maybe)
                    {
                        return false;
                    }

                    if (expression is Expr.Fun callback)
                    {
                        if (closure is not null)
                        {
                            return false;
                        }

                        closure = callback;
                        callbackOwner = clause;
                    }
                }
            }

            if (closure is null || callbackOwner is null)
            {
                return true;
            }

            if (closure.SelfName is not null
                || LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk)
                    .Any(expression => expression is Expr.FunctionReference or Expr.ListComprehension
                        or Expr.MapComprehension or Expr.BinaryComprehension
                        || expression is Expr.Fun sibling && !ReferenceEquals(sibling, closure)))
            {
                return false;
            }

            if (callbackOwner.Guard is not null || EntryShape(callbackOwner.Patterns[0]) is not Pattern.Tuple tuple
                || !HasTupleTag(tuple, out _)
                || function.Clauses.Count(clause => EntryShape(clause.Patterns[0]) is Pattern.Tuple candidate
                    && candidate.Items.Count == tuple.Items.Count) != 1)
            {
                return false;
            }

            if (closure.Clauses.All(clause => clause.Guard is null && clause.Body is Expr.Literal
                && !clause.Patterns.SelectMany(LocalFunctionEntries.PatternExpressions).Any())
                && LocalFunctionEntries.Walk(callbackOwner.Body).OfType<Expr.Call>().Any(call =>
                    call.Arguments.Any(argument => ReferenceEquals(argument, closure))
                        && TryResolveOrdinaryCallTarget(call, out _)))
            {
                return true;
            }

            if (!allowBoundCallback || callbackOwner.Body is not
                Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                        Value: Expr.Fun initializer
                    },
                        _, ..
                    ]
                } sequence
                || !ReferenceEquals(initializer, closure)
                || callbackOwner.Patterns.SelectMany(Semantics.Variables).Contains(binding.Name, StringComparer.Ordinal))
            {
                return false;
            }

            // A single bound callback expands only in its own tuple arm. No other generated
            // function or competing fun can change its ordinal when the entry arms are grouped.
            var uses = sequence.Items.Skip(1).SelectMany(LocalFunctionEntries.Walk)
                .OfType<Expr.Variable>().Where(variable => variable.Name == binding.Name).ToArray();

            return uses is [var input] && sequence.Items.Skip(1).OfType<Expr.Call>().Any(call =>
                call.Arguments.Any(argument => ReferenceEquals(argument, input))
                    && TryResolveOrdinaryCallTarget(call, out _));
        }

        private static Clause OmitGroupedEntryAtom(Clause clause) => clause with
        {
            Patterns = [new Pattern.Variable(VariableScopeNames.Wildcard), .. clause.Patterns.Skip(1)]
        };

        private void EmitGroupedTupleFallback(
            Clause clause,
            Dictionary<int, int> frames,
            int frameKey = TupleFallbackFrame
        )
        {
            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (AttributeLiteral.TryNormalizeConstant(clause.Body, out Term constant))
            {
                owner.EmitConstant(constant, 0);
                owner.instructions.WriteByte(Return);

                return;
            }

            if (clause.Body is Expr.Variable { Name: not VariableScopeNames.Wildcard } variable
                && Array.IndexOf(parameters, variable.Name) is >= 0 and var result)
            {
                if (result != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        result,
                        XRegisterTag,
                        0
                    );
                }

                owner.instructions.WriteByte(Return);

                return;
            }

            if (clause.Body is Expr.Call call && ReadEntryCall(call, parameters) is { } tail)
            {
                owner.EmitOrderedTailMoves(tail.Moves, tail.Constants);
                EmitRegisterTailTarget(tail.Call with { Module = tail.Module }, tail.Call.Arguments.Count);

                return;
            }

            if (!owner.ModuleOptimizationDisabled)
            {
                var checkedEntry = parameters.Select((name, register) => (name, register))
                    .Where(input => input.name != VariableScopeNames.Wildcard)
                    .ToDictionary(input => input.name, input => (input.register, (int?)null), StringComparer.Ordinal);
                if (TryEmitSingleEntryEffect(clause, checkedEntry))
                {
                    return;
                }
            }

            var used = ReadUsedEntryParameters(clause);
            var inputs = parameters.Select((name, register) => (Variable: new Pattern.Variable(name), Register: register))
                .Where(binding => binding.Variable.Name != VariableScopeNames.Wildcard
                    && (used is null || used.Contains(binding.Variable.Name))).ToArray();
            EmitEntryClauseBody(
                clause,
                inputs,
                frameKey,
                frames,
                reusedTail: null,
                deferred: null,
                literalDispatch: false
            );
        }

        private bool TryEmitConstructedEntryWithFallback(FunctionDefinition function)
        {
            if (function.Clauses is not [var first, { Guard: null } fallback] || function.Arity == 0
                || !HasUnconditionalParameters(fallback))
            {
                return false;
            }

            var parameters = fallback.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            int result = -1;
            Term? constant = null;
            EntryCall? tail = null;
            List<(int Register, Term? Literal)>? tuple = null;
            if (fallback.Body is Expr.Variable { Name: not VariableScopeNames.Wildcard } variable)
            {
                result = Array.IndexOf(parameters, variable.Name);
                if (result < 0)
                {
                    return false;
                }
            }
            else if (fallback.Body is Expr.Call call)
            {
                tail = ReadEntryCall(call, parameters);
                if (tail is null)
                {
                    return false;
                }
            }
            else if (fallback.Body is Expr.Tuple construction && construction.Items.Any(item => item is Expr.Variable))
            {
                tuple = [];
                foreach (Expr item in construction.Items)
                {
                    if (item is Expr.Variable field && Array.IndexOf(parameters, field.Name) is int register && register >= 0)
                    {
                        tuple.Add((register, null));
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(item, out Term literal))
                    {
                        tuple.Add((-1, literal));
                    }
                    else
                    {
                        return false;
                    }
                }
            }
            else if (!AttributeLiteral.TryNormalizeConstant(fallback.Body, out constant))
            {
                return false;
            }

            int failure = owner.nextLabel;
            bool emitted = first.Patterns[0] switch
            {
                Pattern.Tuple { } => TryEmitTupleEntryWithRegisterFields(
                    first,
                    failure,
                    baseSlot: null,
                    reserveFailure: ReserveFailure
                )
                    || TryEmitTupleEntryWithRegisterFields(
                        first,
                        failure,
                        nextSlot,
                        ReserveFailure,
                        checkShape: true
                    )
                    || TryEmitPlannedTupleEntry(first, failure, ReserveFailure),
                Pattern.List { } when first.Body is Expr.Call { DynamicRemote: false } =>
                    TryEmitConsEntryInRegisters(
                        first,
                        0,
                        failure,
                        EmitListTest
                    ),
                _ => false
            };
            if (!emitted)
            {
                return false;
            }

            Mark(failure);
            if (tail is not null)
            {
                owner.EmitArgumentMoves(tail.Moves, tail.Constants);
                EmitRegisterTailTarget(tail.Call with { Module = tail.Module }, tail.Call.Arguments.Count);
            }
            else
            {
                if (tuple is not null)
                {
                    owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Count + 1);
                    owner.Operand(BeamWire.UnsignedTag, tuple.Max(field => field.Register) + 1);
                    owner.Op(PutTuple, XRegisterTag, 0);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, tuple.Count);
                    foreach (var (register, literal) in tuple)
                    {
                        if (literal is null)
                        {
                            owner.Operand(XRegisterTag, register);
                        }
                        else
                        {
                            owner.LiteralOperand(literal);
                        }
                    }
                }
                else if (constant is not null)
                {
                    owner.EmitConstant(constant, 0);
                }
                else if (result != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        result,
                        XRegisterTag,
                        0
                    );
                }

                owner.instructions.WriteByte(Return);
            }

            return true;

            void ReserveFailure() => Label();

            void EmitListTest()
            {
                ReserveFailure();
                owner.EmitNonemptyList(0, failure);
            }
        }

        private bool TryEmitDeferredRecordList(Clause clause, int failure)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple record, Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call first,
                            Expr.Call { Arguments: [var prefix, Expr.List { Tail: null } list] } second,
                            Expr.Tuple { Items: [Expr.Literal result, Expr.Variable returned] }
                        ]
                    }
                } || returned.Name != saved.Name || !HasTupleTag(record, out Atom tag)
                || record.Items.Skip(1).Any(item => item is not Pattern.Variable { })
                || list.Items.Count == 0 || list.Items.Count >= FirstReservedXRegister
                || ReadEntryCall(first, []) is not { } firstCall
                || !TryResolveOrdinaryCall(second, out string? module, preparedArgument: 1)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term constant))
            {
                return false;
            }

            var names = record.Items.Skip(1).Cast<Pattern.Variable>().Select(field => field.Name).ToArray();
            if (saved.Name == VariableScopeNames.Wildcard || names.Contains(saved.Name, StringComparer.Ordinal)
                || names.Where(name => name != VariableScopeNames.Wildcard).Distinct(StringComparer.Ordinal).Count()
                    != names.Count(name => name != VariableScopeNames.Wildcard))
            {
                return false;
            }

            var fields = new int[list.Items.Count];
            for (int index = 0; index < fields.Length; index++)
            {
                if (list.Items[index] is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard
                    || (fields[index] = Array.IndexOf(names, variable.Name) + 1) == 0)
                {
                    return false;
                }
            }

            EmitDetailRecordTest(
                0,
                record.Items.Count,
                tag,
                failure
            );
            EmitFrameAllocation(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitEntryCall(firstCall);
            owner.Op(TestHeap, BeamWire.UnsignedTag, fields.Length * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 0);
            for (int index = 0; index < fields.Length; index++)
            {
                owner.Op(GetTupleElement, YRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, fields[index]);
                owner.Operand(XRegisterTag, index);
            }

            for (int index = fields.Length - 1; index >= 0; index--)
            {
                owner.Op(PutList, XRegisterTag, index);
                if (index == fields.Length - 1)
                {
                    owner.LiteralOperand(Nil.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, index + 1);
                }

                owner.Operand(XRegisterTag, Math.Max(index, 1));
            }

            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitConstant(constant, 0);
            owner.EmitCallLine(second, CallLocation(first, location));
            Call(module, second.Function, 2);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitSharedTaggedTupleDispatch(FunctionDefinition function, int failure)
        {
            if (function.Arity == 0 || function.Clauses is not [var left, var right]
                || left.Patterns[0] is not Pattern.Tuple first || right.Patterns[0] is not Pattern.Tuple second
                || first.Items.Count != second.Items.Count
                || !HasTupleTag(first, out Atom tag) || !HasTupleTag(second, out Atom otherTag)
                || !tag.Equals(otherTag))
            {
                return false;
            }

            int selector = -1;
            Atom? leftKey = null;
            Atom? rightKey = null;
            var sharedFields = new HashSet<int>();
            for (int index = 1; index < first.Items.Count; index++)
            {
                if (first.Items[index] is not Pattern.Literal a || second.Items[index] is not Pattern.Literal b)
                {
                    continue;
                }

                if (a.Value.Equals(b.Value))
                {
                    sharedFields.Add(index);
                }
                else if (selector < 0 && a.Value is Atom firstKey && b.Value is Atom secondKey)
                {
                    selector = index;
                    leftKey = firstKey;
                    rightKey = secondKey;
                }
            }

            if (selector < 0)
            {
                return false;
            }

            sharedFields.Add(selector);
            if (!TryEmitPlannedTupleEntry(
                left,
                failure,
                checkedRootFields: sharedFields,
                validateOnly: true
            )
                || !TryEmitPlannedTupleEntry(
                    right,
                    failure,
                    checkedRootFields: sharedFields,
                    validateOnly: true
                ))
            {
                return false;
            }

            if (TermOrder.Compare(leftKey!, rightKey!, exact: true) > 0)
            {
                (leftKey, rightKey) = (rightKey, leftKey);
                (left, right) = (right, left);
            }

            int register = function.Arity;
            EmitDetailRecordTest(
                0,
                first.Items.Count,
                tag,
                failure
            );
            foreach (int field in sharedFields.Order())
            {
                if (field == selector)
                {
                    continue;
                }

                owner.EmitTuplePart(0, field, register);
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(((Pattern.Literal)first.Items[field]).Value);
            }

            int rightLabel = Label();
            int leftLabel = Label();
            owner.EmitTuplePart(0, selector, register);
            owner.EmitAtomSelection(
                register,
                failure,
                leftKey!.Name,
                leftLabel,
                rightKey!.Name,
                rightLabel
            );
            int slotBase = nextSlot;
            Mark(rightLabel);
            TryEmitPlannedTupleEntry(right, failure, checkedRootFields: sharedFields);
            nextSlot = slotBase;
            Mark(leftLabel);

            return TryEmitPlannedTupleEntry(left, failure, checkedRootFields: sharedFields);
        }

        private bool TryEmitTupleEntryCallSequence(Clause clause, int failure)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple tuple],
                    Body: Expr.Sequence { Items: [Expr.Call firstCall, _, ..] } sequence
                }
                || tuple.Items.Count >= FirstReservedXRegister
                || tuple.Items.Any(field => field is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var fields = tuple.Items.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings(fields))
            {
                return false;
            }

            string[] parameters = [VariableScopeNames.Wildcard, .. fields.Select(field => field.Name)];
            if (ReadEntryCall(firstCall, parameters) is not { } first)
            {
                return false;
            }

            var continuation = new List<(EntryCall Call, int? ListDestination)>();
            for (int index = sequence.Items.Count - 1; index > 0; index--)
            {
                if (sequence.Items[index] is not Expr.Call call
                    || ReadEntryCall(call, [], parameters) is not { } step)
                {
                    return false;
                }

                continuation.Add((step, null));
            }

            EmitTupleShapeTest(
                XRegisterTag,
                0,
                fields.Length,
                failure
            );
            EmitEntryCallChain(
                first,
                parameters,
                continuation,
                relocateBeforeTrim: true,
                entryTupleArity: fields.Length
            );

            return true;
        }

        private bool TryEmitPlannedTupleEntry(
            Clause clause,
            int failure,
            Action? reserveFailure = null,
            HashSet<int>? checkedRootFields = null,
            bool validateOnly = false,
            SharedNestedEntryContext? sharedEntry = null,
            bool requireSingleEffect = false
        )
        {
            if (requireSingleEffect && (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || clause.Guard is not null || clause.Patterns[0] is not Pattern.Tuple primary
                || !primary.Items.Any(item => item is Pattern.Tuple)))
            {
                return false;
            }

            if (sharedEntry?.CheckedAtomArgument is null
                && ((sharedEntry is not null ? EntryShape(clause.Patterns[0]) : clause.Patterns[0]) is not Pattern.Tuple root
                || reserveFailure is not null && checkedRootFields is null && clause.Guard is null && !root.Items.Any(item => item is Pattern.Tuple)))
            {
                return false;
            }

            var sharedNested = sharedEntry?.Nested;
            int arity = clause.Patterns.Count;
            int nextRegister = sharedNested is null ? arity
                : Math.Max(sharedNested.Register, sharedNested.Projections.Values.DefaultIfEmpty(-1).Max()) + 1;
            if (sharedEntry?.ProjectedRootFields is { Count: > 0 } projectedRoot)
            {
                nextRegister = Math.Max(nextRegister, projectedRoot.Values.Max() + 1);
            }

            int? selector = sharedEntry?.ConsumedSelectorRegister;
            int? freeSecondaryProjection = selector;
            bool orderConstructorFirst = selector is not null || requireSingleEffect;
            var secondaryChecks = new List<Action>();
            var checks = secondaryChecks;
            var bindings = new Dictionary<string, (int Input, int? Field)>(StringComparer.Ordinal);
            List<Pattern>? checkedConsHeads = null;
            for (int index = sharedEntry?.CheckedAtomArgument is null ? 1 : 0; index < arity; index++)
            {
                if (index == sharedEntry?.CheckedAtomArgument)
                {
                    continue;
                }

                if (!(sharedEntry is not null || requireSingleEffect ? PlanArgument(clause.Patterns[index], index)
                    : clause.Patterns[index] is Pattern.Variable parameter && AddBinding(parameter, index, null)))
                {
                    return false;
                }
            }

            if (orderConstructorFirst)
            {
                // Constructor columns precede the remaining arguments in OTP match_clause.
                checks = [];
            }

            if (sharedEntry?.CheckedAtomArgument is null && !PlanArgument(clause.Patterns[0], 0))
            {
                return false;
            }

            if (orderConstructorFirst)
            {
                checks.AddRange(secondaryChecks);
            }

            var parameters = bindings.Keys.Select(name => new Pattern.Variable(name)).ToArray();
            var used = ReadUsedEntryParameters(new Clause(parameters, null, clause.Body));
            if (!PlanGuard(clause.Guard) || nextRegister >= FirstReservedXRegister)
            {
                return false;
            }

            if (validateOnly)
            {
                return true;
            }

            if (requireSingleEffect)
            {
                return TryEmitSingleEntryEffect(clause, bindings, EmitChecks);
            }

            EmitChecks();
            if (sharedEntry is not null && ReadCheckedEntryRecordCallUpdate(clause, bindings) is { } update)
            {
                update();
                peakSlot = Math.Max(peakSlot, nextSlot + 1);

                return true;
            }

            if (sharedEntry?.Failures is { } effectFailures && (TryEmitFiniteEntryEffects(clause.Body, bindings, effectFailures)
                || TryEmitSelectedEntryEffectResult(clause, bindings, effectFailures)
                || TryEmitSingleEntryEffect(clause, bindings) || TryEmitLinearEntryEffects(clause, bindings)))
            {
                return true;
            }
            if (sharedEntry is not null && used is not null
                && ReadDeferredEntryRecordFields(clause, bindings, parameters) is { } deferred)
            {
                clause = clause with { Body = deferred };
                used = ReadUsedEntryParameters(new Clause(parameters, null, deferred));
            }

            if (sharedEntry is not null && used is not null
                && ReadDeferredRecordListSelector(
                    clause,
                    bindings,
                    parameters
                ) is { } deferredSelector)
            {
                clause = clause with { Body = deferredSelector };
                used = ReadUsedEntryParameters(new Clause(parameters, null, deferredSelector));
            }

            if (sharedEntry is not null && used is not null
                && ReadDeferredRecordListTails(
                    clause,
                    bindings,
                    parameters
                ) is { } deferredTails)
            {
                clause = clause with { Body = deferredTails };
                used = ReadUsedEntryParameters(new Clause(parameters, null, deferredTails));
            }

            var saved = bindings.Where(binding => used is null || used.Contains(binding.Key)).ToArray();
            var initialProjection = ReadInitialEntryProjection(clause.Body, bindings, parameters);
            if (initialProjection is { } projection)
            {
                saved = saved.Where(binding => binding.Key != projection.Name).ToArray();
            }

            Expr.Call? forwardedCall = null;
            (int Input, int Field) forwardedField = default;
            (int? Slot, Term? Constant)[]? forwardedOperands = null;
            if (clause.Body is Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } result,
                        Value: Expr.Call
                        {
                            Module: not null and not ErlangModuleNames.Module, DynamicRemote: false,
                            Arguments: [Expr.Variable argument]
                        } call
                    },
                Expr.Tuple resultTuple
            ]
                } && !bindings.ContainsKey(result.Name)
                && bindings.TryGetValue(argument.Name, out var source) && source.Field is int fieldIndex)
            {
                var surviving = saved.Where(binding => binding.Key != argument.Name).ToArray();
                var slots = surviving.Select((binding, index) => (binding.Key, Slot: nextSlot + surviving.Length - 1 - index))
                    .ToDictionary(binding => binding.Key, binding => binding.Slot, StringComparer.Ordinal);
                if (TryReadBoundTupleOperands(
                    resultTuple,
                    result.Name,
                    slots,
                    out var operands
                ))
                {
                    saved = surviving;
                    forwardedCall = call;
                    forwardedField = (source.Input, fieldIndex);
                    forwardedOperands = operands;
                }
            }
            EmitFrameAllocation(nextRegister, frameSize);
            EmitFrameInitialization(saved.Length, frameSize);
            variables = new(StringComparer.Ordinal);
            int bindingBase = nextSlot;
            var incomingRecords = checkedRecordBindings;

            foreach (var (name, (input, field)) in saved)
            {
                int slot = bindingBase + saved.Length - 1 - (Slot() - bindingBase);
                if (field is int position)
                {
                    owner.Op(GetTupleElement, XRegisterTag, input);
                    owner.Operand(BeamWire.UnsignedTag, position);
                    owner.Operand(YRegisterTag, slot);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        input,
                        YRegisterTag,
                        slot
                    );
                }

                variables.Add(name, slot);
            }

            if (sharedEntry is not null)
            {
                checkedRecordBindings = new(checkedRecordBindings, StringComparer.Ordinal);
                foreach (var pattern in clause.Patterns)
                {
                    RememberEntryPatternRecords(pattern);
                }

                if (checkedConsHeads is { } heads)
                {
                    foreach (Pattern head in heads)
                    {
                        RememberEntryPatternRecords(head);
                    }
                }
            }

            if (forwardedCall is not null)
            {
                owner.EmitTuplePart(forwardedField.Input, forwardedField.Field, 0);
                owner.EmitCallLine(forwardedCall, location);
                Call(forwardedCall.Module, forwardedCall.Function, 1);
                EmitTupleWithX0(forwardedOperands!);
                owner.EmitFrameReturn(frameSize);
            }
            else if (initialProjection is { } initial)
            {
                owner.EmitTuplePart(initial.Input, initial.Field, 0);
                owner.EmitCallLine(initial.Call, location);
                Call(initial.Module, initial.Call.Function, 1);
                Expression(initial.Continuation);
                owner.EmitFrameReturn(frameSize);
            }
            else if (!TailLocal(clause.Body))
            {
                if (clause.Body is not Expr.Sequence { Items: [var resultBinding, var resultValue] }
                    || !TryEmitBoundCallTuple(resultBinding, resultValue))
                {
                    Expression(clause.Body);
                }
                owner.EmitFrameReturn(frameSize);
            }

            checkedRecordBindings = incomingRecords;

            return true;

            void EmitChecks()
            {
                reserveFailure?.Invoke();
                foreach (Action check in checks)
                {
                    check();
                }
            }

            bool PlanArgument(Pattern pattern, int input)
            {
                return pattern switch
                {
                    Pattern.Variable variable => AddBinding(variable, input, null),
                    Pattern.Tuple tuple => PlanTuple(tuple, input),
                    AliasPattern alias when TryReadPatternAlias(alias, out var variable, out var shape)
                        && shape is Pattern.Tuple tuple && AddBinding(variable, input, null) => PlanTuple(tuple, input),
                    _ => false
                };
            }

            bool AddBinding(Pattern.Variable variable, int input, int? field) =>
                variable.Name == VariableScopeNames.Wildcard || bindings.TryAdd(variable.Name, (input, field));

            bool PlanTupleFieldBinding(Pattern.Variable variable, int input, int field)
            {
                int? carried = input == 0 && sharedEntry?.CarriedRootField is { } projection && projection.Field == field
                    ? projection.Register : null;
                if (carried is null && input == 0
                    && sharedEntry?.ProjectedRootFields?.TryGetValue(field, out int shared) == true)
                {
                    carried = shared;
                }
                if (AddBinding(variable, carried ?? input, carried.HasValue ? null : field))
                {
                    return true;
                }

                if (input != 0 || orderConstructorFirst || sharedEntry?.MatchRepeatedRootFields != true
                    || !bindings.TryGetValue(variable.Name, out var previous) || previous.Input == input)
                {
                    return false;
                }

                int observed = carried ?? nextRegister;
                int expected = previous.Field.HasValue ? nextRegister + (carried.HasValue ? 0 : 1) : previous.Input;
                if (expected >= FirstReservedXRegister)
                {
                    return false;
                }

                checks.Add(() =>
                {
                    if (!carried.HasValue)
                    {
                        owner.EmitTuplePart(input, field, observed);
                    }

                    if (previous.Field is int position)
                    {
                        owner.EmitTuplePart(previous.Input, position, expected);
                    }

                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, expected);
                    owner.Operand(XRegisterTag, observed);
                });

                return true;
            }

            bool PlanGuard(Expr? guard)
            {
                if (guard is null)
                {
                    return true;
                }

                if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
                {
                    return PlanGuard(conjunction.Left) && PlanGuard(conjunction.Right);
                }

                if (guard is not Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module,
                        DynamicRemote: false,
                        Arguments: [Expr.Variable variable]
                    } call || !owner.ResolvesErlangBif(call)
                    || !bindings.TryGetValue(variable.Name, out var binding))
                {
                    return false;
                }

                byte opcode = TypeGuardOpcode(call);
                if (opcode == 0)
                {
                    return false;
                }

                int register = binding.Input;
                if (binding.Field is int field)
                {
                    register = nextRegister;
                    int destination = register;
                    checks.Add(() => owner.EmitTuplePart(binding.Input, field, destination));
                    if (used is null || used.Contains(variable.Name))
                    {
                        nextRegister++;
                        bindings[variable.Name] = (register, null);
                    }
                }

                checks.Add(() =>
                {
                    owner.Op(opcode, LabelTag, failure);
                    owner.Operand(XRegisterTag, register);
                });

                return true;
            }

            int ReserveNestedProjection(int input)
            {
                if (input > 0 && input < arity && freeSecondaryProjection is int register)
                {
                    freeSecondaryProjection = null;

                    return register;
                }

                return nextRegister++;
            }

            bool PlanConsTupleField(
                int input,
                int field,
                Pattern.List list,
                Pattern.Variable tail
            )
            {
                Pattern head = list.Items[0];
                Pattern.Variable? alias = null;
                Pattern shape = head;
                if (head is AliasPattern aliased && TryReadPatternAlias(aliased, out var name, out var inner))
                {
                    alias = name;
                    shape = inner;
                }

                if (shape is not Pattern.Tuple tuple)
                {
                    return false;
                }

                // Keep both incoming arguments intact for every unchecked shape edge.
                int headRegister = nextRegister++;
                int tailRegister = nextRegister++;
                if (alias is not null && !AddBinding(alias, headRegister, null))
                {
                    return false;
                }

                checks.Add(() =>
                {
                    owner.EmitTuplePart(input, field, headRegister);
                    owner.EmitNonemptyList(headRegister, failure);
                    owner.EmitListParts(
                        headRegister,
                        XRegisterTag,
                        headRegister,
                        XRegisterTag,
                        tailRegister
                    );
                });

                if (!PlanTuple(tuple, headRegister) || !AddBinding(tail, tailRegister, null))
                {
                    return false;
                }

                (checkedConsHeads ??= []).Add(head);

                return true;
            }

            bool PlanCheckedRecordListPrefix(
                int input,
                int field,
                Pattern.List list,
                Pattern.Variable tail
            )
            {
                int cursor = nextRegister++;
                checks.Add(() => owner.EmitTuplePart(input, field, cursor));
                foreach (Pattern item in list.Items)
                {
                    if (item is Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    {
                        checks.Add(() =>
                        {
                            owner.EmitNonemptyList(cursor, failure);
                            owner.Op(GetTail, XRegisterTag, cursor);
                            owner.Operand(XRegisterTag, cursor);
                        });
                        continue;
                    }

                    int head = nextRegister++;
                    checks.Add(() =>
                    {
                        owner.EmitNonemptyList(cursor, failure);
                        owner.EmitListParts(
                            cursor,
                            XRegisterTag,
                            head,
                            XRegisterTag,
                            cursor
                        );
                    });

                    if (item is Pattern.Variable variable)
                    {
                        if (!AddBinding(variable, head, null))
                        {
                            return false;
                        }

                        continue;
                    }

                    if (item is AliasPattern alias && TryReadPatternAlias(alias, out var name, out var original))
                    {
                        if (!AddBinding(name, head, null))
                        {
                            return false;
                        }

                        if (original is not Pattern.Tuple aliased || !PlanTuple(aliased, head))
                        {
                            return false;
                        }
                    }
                    else if (item is not Pattern.Tuple tuple || !PlanTuple(tuple, head))
                    {
                        return false;
                    }

                    (checkedConsHeads ??= []).Add(item);
                }

                // Only the projected list cursor changes. Every rejection can
                // use the two original entry arguments, even on a later cell.
                return AddBinding(tail, cursor, null);
            }

            bool PlanTuple(Pattern.Tuple tuple, int input, int? checkedColumn = null)
            {
                bool tagged = HasTupleTag(tuple, out Atom tag);
                int reject = failure;
                if (tagged && sharedEntry is { EntryFailure: var outside, Fallback: { } finalFallback }
                    && input < arity && EntryShape(finalFallback.Patterns[input]) is Pattern.Tuple final
                    && final.Items.Count == tuple.Items.Count && HasTupleTag(final, out Atom finalTag) && tag.Equals(finalTag))
                {
                    reject = outside;
                }

                if (checkedColumn is null && (input != 0 || checkedRootFields is null))
                {
                    checks.Add(tagged
                        ? () => EmitDetailRecordTest(
                            input,
                            tuple.Items.Count,
                            tag,
                            reject
                        )
                        : () => EmitTupleShapeTest(
                            XRegisterTag,
                            input,
                            tuple.Items.Count,
                            failure
                        ));
                }
                for (int index = tagged ? 1 : 0; index < tuple.Items.Count; index++)
                {
                    if (checkedColumn == index || input == 0 && checkedRootFields?.Contains(index) == true)
                    {
                        continue;
                    }

                    int field = index;
                    int scratch = nextRegister;
                    switch (tuple.Items[index])
                    {
                        case Pattern.Any { }:
                            break;
                        case Pattern.Variable variable when checkedColumn is not null
                            && sharedNested is not null && sharedNested.Projections.TryGetValue(field, out int projected):
                            if (!AddBinding(variable, projected, null))
                            {
                                return false;
                            }

                            break;
                        case Pattern.Variable variable when PlanTupleFieldBinding(variable, input, field):
                            break;
                        case Pattern.Literal literal:
                            int operand = selector is int consumed
                                && sharedEntry?.ProjectedRootFields?.Values.Contains(input) == true
                                ? consumed
                                : scratch;
                            checks.Add(() =>
                            {
                                owner.EmitTuplePart(input, field, operand);
                                owner.Op(ExactEqualTest, LabelTag, failure);
                                owner.Operand(XRegisterTag, operand);
                                owner.LiteralOperand(literal.Value);
                            });
                            break;
                        case Pattern.List { Items.Count: > 0, Tail: Pattern.Variable finalTail } prefix
                            when sharedEntry?.CheckedListPrefixInput == input:
                            if (!PlanCheckedRecordListPrefix(
                                input,
                                field,
                                prefix,
                                finalTail
                            ))
                            {
                                return false;
                            }

                            break;
                        case Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Variable { Name: not VariableScopeNames.Wildcard }],
                            Tail: Erlang.Pattern.Variable listTail
                        } variableHead
                            when tagged && input > 0 && input < arity
                                && sharedEntry is { CheckedAtomArgument: 0, AllowConsTupleField: true }:
                            if (!PlanCheckedRecordListPrefix(
                                input,
                                field,
                                variableHead,
                                listTail
                            ))
                            {
                                return false;
                            }

                            break;
                        case Pattern.List { Items: [_], Tail: Pattern.Variable tail } list
                            when sharedEntry?.AllowConsTupleField == true:
                            if (!PlanConsTupleField(
                                input,
                                field,
                                list,
                                tail
                            ))
                            {
                                return false;
                            }

                            break;
                        case Pattern.Tuple nested when input == 0 && sharedNested?.Field == field:
                            if (!PlanTuple(nested, sharedNested.Register, sharedNested.Selector))
                            {
                                return false;
                            }

                            break;
                        case Pattern.Tuple nested when input == 0
                            && sharedEntry?.ProjectedRootFields?.TryGetValue(field, out int projectedRootRegister) == true:
                            if (!PlanTuple(nested, projectedRootRegister))
                            {
                                return false;
                            }

                            break;
                        case AliasPattern alias when (sharedEntry?.CheckedAtomArgument is not null
                            || sharedEntry?.ProjectedRootFields is not null)
                            && TryReadPatternAlias(alias, out var nestedAlias, out var nestedShape) && nestedShape is Pattern.Tuple aliased:
                            int nestedRegister = ReserveNestedProjection(input);
                            checks.Add(() => owner.EmitTuplePart(input, field, nestedRegister));
                            if (!AddBinding(nestedAlias, nestedRegister, null) || !PlanTuple(aliased, nestedRegister))
                            {
                                return false;
                            }

                            break;
                        case Pattern.Tuple nested:
                            int tupleRegister = ReserveNestedProjection(input);
                            checks.Add(() => owner.EmitTuplePart(input, field, tupleRegister));
                            if (!PlanTuple(nested, tupleRegister))
                            {
                                return false;
                            }

                            break;
                        default:
                            return false;
                    }
                }

                return true;
            }
        }

        private bool HasProvenEntryTupleShape(
            FunctionDefinition function,
            int input,
            int arity,
            Atom? tag,
            bool includeCallResults = false
        )
        {
            return !owner.IsDeclaredNative((function.Name, function.Arity))
                && HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, invocation) =>
                {
                    Expr argument = invocation.Arguments[input];
                    if (argument is Expr.RecordConstruction { Wildcard: null } record)
                    {
                        argument = RecordExpressions.Create(record);
                    }

                    if (argument is Expr.Tuple tuple)
                    {
                        return tuple.Items.Count == arity && (tag is null || tuple.Items[0] is Expr.Literal { Value: Atom value }
                            && value.Equals(tag));
                    }

                    if (includeCallResults && tag is null && argument is Expr.Call call)
                    {
                        return HasFixedTupleCallResult(call, arity);
                    }

                    return argument is Expr.Variable variable && caller.Clauses.Any(clause =>
                        clause.Patterns.Any(pattern => pattern is AliasPattern
                        {
                            Left: Pattern.Tuple matched, Right: Pattern.Variable alias
                        } && alias.Name == variable.Name && matched.Items.Count == arity
                            && (tag is null || matched.Items[0] is Pattern.Literal { Value: Atom value } && value.Equals(tag)))
                        && HasUnshadowedInvocation(clause, invocation));
                }
                );
        }

        private static bool HasUnshadowedInvocation(Clause clause, Expr.Call invocation)
        {
            var expressions = LocalFunctionEntries.ClauseExpressions([clause]).SelectMany(LocalFunctionEntries.Walk).ToArray();

            return expressions.Any(expression => ReferenceEquals(expression, invocation))
                && !expressions.Any(expression =>
                    expression is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension
                    && LocalFunctionEntries.Walk(expression).Any(nested => ReferenceEquals(nested, invocation)));
        }

        private bool TryEmitTupleEntryWithRegisterFields(
            Clause clause,
            int failure,
            int? baseSlot,
            Action? reserveFailure = null,
            bool checkShape = false,
            int? groupedInput = null
        )
        {
            int tupleInput = groupedInput ?? 0;
            bool singleEntry = baseSlot is null;
            if (singleEntry && reserveFailure is null)
            {
                tupleInput = Array.FindIndex(clause.Patterns.ToArray(), pattern => pattern is Pattern.Tuple);
            }

            if (clause.Guard is not null || tupleInput < 0)
            {
                return false;
            }

            Pattern root = clause.Patterns[tupleInput];
            Pattern.Variable? tupleAlias = null;
            if (groupedInput is not null && root is AliasPattern alias
                && TryReadPatternAlias(alias, out var aliasVariable, out var shape))
            {
                tupleAlias = aliasVariable;
                root = shape;
            }

            if (root is not Pattern.Tuple tuple)
            {
                return false;
            }

            bool selectorCase = ReadCallSelectorCase(clause.Body, out _) is not null;
            if (singleEntry && !selectorCase && clause.Body is not Expr.Call { DynamicRemote: false })
            {
                return false;
            }

            bool needsShape = singleEntry || checkShape;
            Atom? tag = needsShape && HasTupleTag(tuple, out Atom entryTag) ? entryTag : null;
            var names = new HashSet<string>(StringComparer.Ordinal);
            var bindings = new List<(string Name, int Register)>();
            var fields = new List<(int Index, int Register)>();
            var tests = new List<(int Index, Term Literal)>();
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (index == tupleInput)
                {
                    continue;
                }

                if (clause.Patterns[index] is not Pattern.Variable parameter || !AddBinding(parameter, index))
                {
                    return false;
                }
            }

            if (tupleAlias is not null && !AddBinding(tupleAlias, tupleInput))
            {
                return false;
            }

            int live = clause.Patterns.Count;
            for (int index = tag is null ? 0 : 1; index < tuple.Items.Count; index++)
            {
                switch (tuple.Items[index])
                {
                    case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        break;
                    case Pattern.Variable variable when AddBinding(variable, live):
                        fields.Add((index, live++));
                        break;
                    case Pattern.Literal { Value: Atom or Integer or Nil } literal:
                        tests.Add((index, literal.Value));
                        break;
                    default:
                        return false;
                }
            }

            if (live >= BeamWire.MaximumArity)
            {
                return false;
            }

            if (groupedInput is not null && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && clause.Body is Expr.Sequence { Items: [Expr.Call, Expr.Tuple] }
                && HasTupleTag(tuple, out _))
            {
                int argumentCount = clause.Patterns.Count;
                var effectInputs = bindings.ToDictionary(
                    binding => binding.Name,
                    binding => binding.Register < argumentCount
                        ? (binding.Register, (int?)null)
                        : (tupleInput, (int?)fields[binding.Register - argumentCount].Index),
                    StringComparer.Ordinal
                );
                if (TryEmitSingleEntryEffect(
                    clause,
                    effectInputs,
                    EmitTests,
                    projectCheckedFieldsInOrder: true
                ))
                {
                    return true;
                }
            }

            if (selectorCase && tests.Count == 0 && fields is [var projection])
            {
                var registerNames = Enumerable.Repeat(VariableScopeNames.Wildcard, live).ToArray();
                foreach (var (binding, register) in bindings)
                {
                    registerNames[register] = binding;
                }

                var prepared = clause with
                {
                    Patterns = registerNames.Select(name => (Pattern)new Pattern.Variable(name)).ToArray()
                };
                if (ReadEntryRegisterCase(
                    prepared,
                    (tupleInput, projection.Index, projection.Register),
                    projectAnyArgument: true
                ) is { Deferred: not null } registerCase)
                {
                    bool proven = singleEntry && reserveFailure is null
                        && parentFunction is { Clauses.Count: 1 } function
                        && HasProvenEntryTupleShape(
                            function,
                            tupleInput,
                            tuple.Items.Count,
                            tag
                        );
                    if (!proven)
                    {
                        EmitTests();
                    }

                    EmitEntryRegisterCase(registerCase);

                    return true;
                }
            }

            Expr.Call? target = null;
            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            var usedRegisters = new HashSet<int>();
            if (clause.Body is Expr.Call { DynamicRemote: false } call)
            {
                Expr.Call resolved = owner.ResolveImportedCall(call, entries);
                if (resolved.Module != ErlangModuleNames.Module
                    && (resolved.Module is not null || entries.ContainsKey((resolved.Function, resolved.Arguments.Count)))
                    && (!singleEntry || resolved.Module is null && tests.Count == 0 && fields.Count >= 1))
                {
                    target = resolved;
                    var registers = bindings.ToDictionary(binding => binding.Name, binding => binding.Register,
                        StringComparer.Ordinal);
                    for (int index = 0; index < resolved.Arguments.Count; index++)
                    {
                        Expr argument = resolved.Arguments[index];
                        if (argument is Expr.Variable variable && registers.TryGetValue(variable.Name, out int register))
                        {
                            if (register < clause.Patterns.Count
                                && clause.Patterns[register] is Pattern.Variable parameter && parameter.Name == variable.Name
                                && parentFunction is { } function
                                && ReadPrivateIntegerConstant(function, register, new()) is { } integer)
                            {
                                constants.Add((index, integer));
                                continue;
                            }

                            usedRegisters.Add(register);
                            if (register != index || singleEntry || groupedInput is not null)
                            {
                                moves.Add((index, register));
                            }
                        }
                        else if (AttributeLiteral.TryNormalizeConstant(argument, out Term constant))
                        {
                            constants.Add((index, constant));
                        }
                        else
                        {
                            target = null;
                            break;
                        }
                    }
                }
            }

            if (target is null && tupleInput == 0 && tupleAlias is null && clause.Body is Expr.Call constructedCall)
            {
                int lastRegister = fields.Count == 0 ? -1 : fields[^1].Register;
                var registers = bindings.ToDictionary(binding => binding.Name,
                    binding => binding.Register == lastRegister ? 0 : binding.Register, StringComparer.Ordinal);
                if (TryEmitRegisterConstructedArgument(
                    constructedCall,
                    registers,
                    (clause.Patterns.Count, EmitFields),
                    EmitTests
                ))
                {
                    return true;
                }

                void EmitFields()
                {
                    foreach (var (index, register) in fields)
                    {
                        owner.EmitTuplePart(tupleInput, index, register == lastRegister ? tupleInput : register);
                    }
                }
            }

            if (target is not null)
            {
                bool proven = owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    && owner.OnLoadFunction is null && singleEntry && reserveFailure is null && tag is null
                    && parentFunction is { Clauses.Count: 1 } function
                    && HasProvenEntryTupleShape(
                        function,
                        tupleInput,
                        tuple.Items.Count,
                        tag,
                        includeCallResults: true
                    );
                EmitTestsWithShape(proven);
                int lastRegister = singleEntry || groupedInput is not null && !usedRegisters.Contains(tupleInput)
                    ? fields.Where(field => usedRegisters.Contains(field.Register)).Select(field => field.Register).LastOrDefault(-1)
                    : -1;
                if (moves.Any(move => move.Source == lastRegister && move.Destination == lastRegister))
                {
                    lastRegister = -1;
                }
                foreach (var (index, register) in fields)
                {
                    if (usedRegisters.Contains(register))
                    {
                        owner.EmitTuplePart(tupleInput, index, register == lastRegister ? tupleInput : register);
                    }
                }

                if (lastRegister >= 0)
                {
                    for (int index = 0; index < moves.Count; index++)
                    {
                        var (destination, source) = moves[index];
                        if (source == lastRegister)
                        {
                            moves[index] = (destination, tupleInput);
                        }
                    }
                }

                moves.RemoveAll(move => move.Destination == move.Source);
                if (!singleEntry || !TryEmitTupleTailRotation(tupleInput, moves, constants))
                {
                    owner.EmitArgumentMoves(moves, constants);
                }
                EmitRegisterTailTarget(target, target.Arguments.Count);

                return true;
            }

            if (groupedInput is not null && clause.Body is Expr.Variable variableResult
                && bindings.FindIndex(binding => binding.Name == variableResult.Name) is >= 0 and var resultIndex)
            {
                EmitTests();
                int source = bindings[resultIndex].Register;
                if (source > 0 && source < clause.Patterns.Count)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        source,
                        XRegisterTag,
                        0
                    );
                }
                else if (source >= clause.Patterns.Count)
                {
                    owner.EmitTuplePart(tupleInput, fields[source - clause.Patterns.Count].Index, 0);
                }

                owner.instructions.WriteByte(Return);

                return true;
            }

            if (groupedInput is not null && AttributeLiteral.TryNormalizeConstant(clause.Body, out Term constantResult))
            {
                EmitTests();
                owner.EmitConstant(constantResult, 0);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (baseSlot is not int fallbackSlot)
            {
                return false;
            }

            EmitTests();
            nextSlot = fallbackSlot;
            variables = new(StringComparer.Ordinal);
            var parameters = bindings.Select(binding => new Pattern.Variable(binding.Name)).ToArray();
            if (ReadUsedEntryParameters(new Clause(parameters, null, clause.Body)) is { } used)
            {
                bindings.RemoveAll(binding => !used.Contains(binding.Name));
            }

            int arity = clause.Patterns.Count;
            EmitFrameAllocation(arity, frameSize);
            EmitFrameInitialization(bindings.Count, frameSize);
            foreach (var (name, register) in bindings)
            {
                int slot = fallbackSlot + bindings.Count - 1 - (Slot() - fallbackSlot);
                if (register < arity)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        register,
                        YRegisterTag,
                        slot
                    );
                }
                else
                {
                    owner.Op(GetTupleElement, XRegisterTag, tupleInput);
                    owner.Operand(BeamWire.UnsignedTag, fields[register - arity].Index);
                    owner.Operand(YRegisterTag, slot);
                }

                variables.Add(name, slot);
            }

            if (!TailLocal(clause.Body))
            {
                Expression(clause.Body);
                owner.EmitFrameReturn(frameSize);
            }

            return true;

            void EmitTests() => EmitTestsWithShape(skipShape: false);

            void EmitTestsWithShape(bool skipShape)
            {
                reserveFailure?.Invoke();
                if (needsShape && !skipShape)
                {
                    if (tag is not null)
                    {
                        EmitDetailRecordTest(
                            tupleInput,
                            tuple.Items.Count,
                            tag,
                            failure
                        );
                    }
                    else
                    {
                        EmitTupleShapeTest(
                            XRegisterTag,
                            tupleInput,
                            tuple.Items.Count,
                            failure
                        );
                    }
                }

                int scratch = clause.Patterns.Count;
                foreach (var (index, literal) in tests)
                {
                    owner.EmitTuplePart(tupleInput, index, scratch);
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, scratch);
                    owner.LiteralOperand(literal);
                }
            }

            bool AddBinding(Pattern.Variable variable, int register)
            {
                if (variable.Name == VariableScopeNames.Wildcard)
                {
                    return true;
                }

                if (!names.Add(variable.Name))
                {
                    return false;
                }

                bindings.Add((variable.Name, register));

                return true;
            }
        }

        private bool TryEmitTupleTailRotation(
            int start, List<(int Destination, int Source)> moves, List<(int Destination, Term Value)> constants)
        {
            if (moves.Count < 4 || constants.Count != 0)
            {
                return false;
            }

            for (int index = 0; index < moves.Count; index++)
            {
                if (moves[index] != (start + index, start + (index + 1) % moves.Count))
                {
                    return false;
                }
            }

            for (int register = start + 2; register < start + moves.Count; register++)
            {
                owner.Op(Swap, XRegisterTag, register);
                owner.Operand(XRegisterTag, register - 1);
            }

            owner.Op(Swap, XRegisterTag, start);
            owner.Operand(XRegisterTag, start + moves.Count - 1);

            return true;
        }
    }
}
