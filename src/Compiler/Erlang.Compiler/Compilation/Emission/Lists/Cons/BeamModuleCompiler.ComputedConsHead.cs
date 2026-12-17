using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private bool HasRecursiveTupleListResult(
        Expr.Call root,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> functions,
        int arity,
        Atom? tag,
        bool allowNonReturning = false
    )
    {
        if (OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 })
        {
            return false;
        }

        // Visit every normal exit of each producer once. A recursive edge is not evidence
        // for the element type: require a concrete constructor and a proper base case.
        var work = new Stack<Expr>();
        var visited = new HashSet<(string Name, int Arity)>();
        bool baseCase = false;
        bool constructed = false;
        work.Push(root);
        while (work.TryPop(out var value))
        {
            switch (value)
            {
                case Expr.Call exit when allowNonReturning && IsKnownNonreturningLocalResult(exit):
                    break;
                case Expr.Call { Module: null, DynamicRemote: false } call:
                    var key = (call.Function, call.Arguments.Count);
                    if (!functions.TryGetValue(key, out var producer) || IsDeclaredNative(key)
                        || producer.IsInlineFailure || producer.Clauses.Count == 0)
                    {
                        return false;
                    }
                    if (visited.Add(key))
                    {
                        foreach (var clause in producer.Clauses)
                        {
                            work.Push(clause.Body);
                        }
                    }
                    break;
                case Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.Sort or ListModuleNames.Reverse,
                    DynamicRemote: false, Arguments: [var input]
                }:
                    work.Push(input);
                    break;
                // beam_call_types joins the copied left list with the entire
                // right operand. In particular [] ++ Right can be improper.
                // Require both branches to prove the same tuple shape.
                case Expr.Binary { Operator: ErlangOperators.Append } append:
                    work.Push(append.Right);
                    work.Push(append.Left);
                    break;
                case Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.Append,
                    DynamicRemote: false, Arguments: [var left, var right]
                }:
                    work.Push(right);
                    work.Push(left);
                    break;
                case Expr.Sequence { Items: [.., var last] }:
                    work.Push(last);
                    break;
                case Expr.Block block:
                    work.Push(block.Body);
                    break;
                case Expr.Case choice:
                    foreach (var branch in choice.Clauses)
                    {
                        work.Push(branch.Body);
                    }
                    break;
                case Expr.If decision:
                    foreach (var branch in decision.Clauses)
                    {
                        work.Push(branch.Body);
                    }
                    break;
                case Expr.List list:
                    if (!list.Items.All(MatchesElement))
                    {
                        return false;
                    }
                    constructed |= list.Items.Count > 0;
                    if (list.Tail is null)
                    {
                        baseCase = true;
                    }
                    else
                    {
                        work.Push(list.Tail);
                    }
                    break;
                case Expr.Literal { Value: Nil }:
                    baseCase = true;
                    break;
                case Expr.ListComprehension { Items: [var item] } when MatchesElement(item):
                    constructed = true;
                    baseCase = true;
                    break;
                default:
                    return false;
            }
        }

        return baseCase && constructed;

        bool MatchesElement(Expr element) =>
            element is Expr.Tuple tuple && tuple.Items.Count == arity
            && (tag is null || tuple.Items is [Expr.Literal literal, ..] && tag.Equals(literal.Value));
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIndependentMappedCall(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsStrictRecursiveListMapper || function.RecursiveGenerator is not
                {
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: global::Erlang.Pattern.Variable or global::Erlang.Pattern.Any }]
                } || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [global::Erlang.Pattern.Variable or global::Erlang.Pattern.Any], Tail: Pattern.Variable tail }
                    ],
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple tuple], Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable next]
                        } recur
                    }
                } || !DistinctBindings(tail) || recur.Function != function.Name || next.Name != tail.Name
                || tuple.Items.Any(field => field is Expr.Call action
                    ? action.Arguments.Any(arg => !AttributeLiteral.TryNormalizeConstant(arg, out _))
                    : !AttributeLiteral.TryNormalizeConstant(field, out _))
                || ReadComputedConsHead(
                    tuple,
                    recur,
                    [tail.Name],
                    -1,
                    0
                ) is not
                {
                    Saved: [0], HeadCall: { Kept: [], ExtractTail: false } actionPlan
                } result)
            {
                return false;
            }

            int done = Label();
            owner.EmitNonemptyList(0, done);
            // The head is not used in the action or its tuple. Reserve the frame before the split,
            // and leave the generic mapper's invalid-generator continuation intact.
            EmitComputedConsHead(
                result,
                actionPlan with { ExtractTail = true },
                1,
                null,
                0,
                location,
                onlyTail: true
            );
            EmitRecursiveListMappingEnd(function, done);

            return true;
        }

        private bool HasNumericConsInput(FunctionDefinition function, int parameter)
        {
            var pending = new Stack<(FunctionDefinition Function, int Position)>();
            var visited = new HashSet<(string, int, int)>();
            bool seeded = false;
            pending.Push((function, parameter));
            while (pending.TryPop(out var current))
            {
                var (target, index) = current;
                if (!visited.Add((target.Name, target.Arity, index)))
                {
                    continue;
                }
                if (owner.IsDeclaredNative((target.Name, target.Arity))
                    || !HasOnlyLocalCalls(target, target.Arity, (caller, call) => Prove(caller, call, index)))
                {
                    return false;
                }
            }

            return seeded;

            bool Prove(FunctionDefinition caller, Expr.Call use, int index)
            {
                Expr argument = use.Arguments[index];
                if (Numeric(argument))
                {
                    seeded = true;

                    return true;
                }
                if (argument is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                foreach (var clause in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(clause, use) && !FirstGeneratorInput(clause, use))
                    {
                        continue;
                    }
                    for (int i = 0; i < clause.Patterns.Count; i++)
                    {
                        if (clause.Patterns[i] is Pattern.Variable formal && formal.Name == input.Name)
                        {
                            pending.Push((caller, i));

                            return true;
                        }
                    }

                    // Only a matching constructor of this case can bind the selected field.
                    // Standalone atom returns and tuples with a different tag cannot reach it.
                    foreach (var decision in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Case>())
                    {
                        if (decision.Value is not Expr.Call { Module: null, DynamicRemote: false } select
                            || !localFunctions.TryGetValue((select.Function, select.Arguments.Count), out var target)
                            || owner.IsDeclaredNative((target.Name, target.Arity)))
                        {
                            continue;
                        }
                        foreach (var branch in decision.Clauses)
                        {
                            if (branch.Patterns is not [Pattern.Tuple
                                {
                                    Items: [
                                Pattern.Literal { Value: Atom tag }, ..
                            ]
                                } tuple] || !LocalFunctionEntries.Walk(branch.Body).Any(node => ReferenceEquals(node, use)))
                            {
                                continue;
                            }
                            int field = Array.FindIndex(tuple.Items.ToArray(), item => item is Pattern.Variable v && v.Name == input.Name);
                            if (field > 0 && target.Clauses.All(row => NumericField(
                                row.Body,
                                tag,
                                field,
                                tuple.Items.Count
                            )))
                            {
                                seeded = true;

                                return true;
                            }
                        }
                    }
                }

                return false;
            }

            static bool FirstGeneratorInput(Clause clause, Expr.Call use) =>
                clause.Body is Expr.ListComprehension
                {
                    Qualifiers: [
                    ComprehensionQualifier.Generator { Source: Expr.Call { Arguments: [var source] } }, ..
                ]
                } && ReferenceEquals(source, use);

            bool Numeric(Expr value) => value switch
            {
                Expr.Literal { Value: Integer or FloatTerm } => true,
                Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply or ErlangOperators.Divide } => true,
                Expr.Call { Module: null, DynamicRemote: false } call => LocalNumericReturn(call),
                _ => false
            };

            bool NumericField(
                Expr expression,
                Atom tag,
                int index,
                int width
            ) => expression switch
            {
                Expr.Case choice => choice.Clauses.All(branch => NumericField(
                    branch.Body,
                    tag,
                    index,
                    width
                )),
                Expr.If decision => decision.Clauses.All(branch => NumericField(
                    branch.Body,
                    tag,
                    index,
                    width
                )),
                Expr.Sequence { Items: [.., var last] } => NumericField(
                    last,
                    tag,
                    index,
                    width
                ),
                Expr.Literal { Value: Atom } => true,
                Expr.Tuple tuple => tuple.Items.Count != width
                    || tuple.Items[0] is Expr.Literal key && !tag.Equals(key.Value) || Numeric(tuple.Items[index]),
                _ => false
            };
        }

        private bool TryEmitNumericConsProducer(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || owner.IsDeclaredNative((function.Name, 2)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                            Pattern.Literal { Value: Integer emptyKey }, Pattern.Literal { Value: Integer emptyCount }
                        ], Body: var empty
                },
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Integer singleKey }, Pattern.Variable retained],
                    Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Call sample, Expr.Variable stored] }], Tail: null }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable count, Pattern.Literal { Value: Integer stop }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Call source] } map
                },
                {
                    Guard: null, Patterns: [Pattern.Variable left, Pattern.Variable right],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.Call { Arguments: [Expr.Variable amount] } split },
                            Expr.List
                        {
                            Items: [Expr.Tuple { Items: [Expr.Call action, Expr.Variable used] }],
                            Tail: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                    Expr.Binary { Left: Expr.Variable first, Right: Expr.Literal { Value: Integer step } } advance,
                                    Expr.Binary { Left: Expr.Variable second, Right: Expr.Variable decrement } reduce
                                ]
                            } recur
                        }
                        ]
                    }
                }
                ] || !IsNilExpression(empty) || emptyKey.Value >= singleKey.Value || !emptyCount.Equals(stop)
                || IsWildcard(retained) || IsWildcard(count) || retained.Name != stored.Name
                || !DistinctBindings(left, right, bound) || right.Name != amount.Name || left.Name != first.Name || right.Name != second.Name
                || bound.Name != used.Name || bound.Name != decrement.Name || recur.Function != function.Name
                || advance.Operator is not (ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply)
                || reduce.Operator is not (ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply)
                || !localFunctions.TryGetValue((map.Function, 1), out var generator) || !generator.IsRecursiveListMapper
                || ReadEntryCall(sample, []) is not { } once || ReadEntryCall(source, [count.Name]) is not { } generate
                || ReadEntryCall(split, [right.Name]) is not { } divide || !LocalNumericReturn(split)
                || ReadEntryCall(action, []) is not { } effect
                || !HasNumericConsInput(function, 0) || !HasNumericConsInput(function, 1))
            {
                return false;
            }

            int single = Label();
            int check = Label();
            int other = Label();
            int more = Label();
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.Operand(LabelTag, other);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.LiteralOperand(emptyKey);
            owner.Operand(LabelTag, check);
            owner.LiteralOperand(singleKey);
            owner.Operand(LabelTag, single);

            Mark(single);
            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EmitEntryCall(once);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(1);

            Mark(check);
            CheckCount();
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);

            Mark(other);
            CheckCount();
            EmitFrameAllocation(1, 0);
            EmitEntryCall(generate);
            EmitTailLocal(entries[(map.Function, 1)], 1, 0);

            Mark(more);
            EmitGeneralFrame(2, 2, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(divide);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitEntryCall(effect, CallLocation(split, location));
            // Keep the call's result in X0 through both GC points. A tuple is pure, but its
            // two fields have already been evaluated in source order before the recursive call.
            var arithmetic = new RegisterArithmeticPlan(
                [
                new RegisterArithmeticStep(
                    advance,
                    SavedNumber(2),
                    new RegisterArithmeticOperand(-1, step),
                    1,
                    1
                ),
                new RegisterArithmeticStep(
                    reduce,
                    SavedNumber(1),
                    SavedNumber(0),
                    2,
                    2
                )
            ],
                [],
                new HashSet<int>()
            );
            var previous = EmitRegisterArithmetic(arithmetic, CallLocation(action, location));
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.EmitOrderedTailMoves([(0, 1), (1, 2)], []);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            EmitEntryCall(new EntryCall(
                recur,
                null,
                [],
                []
            ), previous);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            ReturnCons(() => owner.Operand(XRegisterTag, 1), 2);

            return true;

            void CheckCount()
            {
                owner.Op(ExactEqualTest, LabelTag, more);
                owner.EmitTypedRegister(1, NumberTypeBits);
                owner.LiteralOperand(stop);
            }

            static RegisterArithmeticOperand SavedNumber(int slot) =>
                new(slot, Type: NumberTypeBits, RegisterTag: YRegisterTag);
        }

        private sealed record ConsHeadCall(
            EntryCall Call,
            int ResultSource,
            int[] Kept,
            bool ExtractTail,
            (int Register, int Field)? DeferredArgument = null
        );

        private ConsCallResult? ReadComputedConsHead(
            Expr head,
            Expr.Call tail,
            string[] inputs,
            int directHead,
            int listInput
        )
        {
            Expr.Call? first = head as Expr.Call;
            EntryConstructedArgument? tuple = null;
            int resultSource = inputs.Length;
            int[] kept = [];
            if (head is Expr.Tuple expression && expression.Items.OfType<Expr.Call>().ToArray() is [var field])
            {
                first = field;
                const string resultName = "\0cons_head_result";
                var rewritten = expression with
                {
                    Items = expression.Items.Select(item => ReferenceEquals(item, field)
                        ? new Expr.Variable(resultName) : item).ToArray()
                };
                tuple = ReadEntryConstructedArgument(rewritten, 1, [.. inputs, resultName]);
                if (tuple is null)
                {
                    return null;
                }

                kept = tuple.Operands.Where(operand => operand.Source.HasValue && operand.Source != resultSource)
                    .Select(operand => operand.Source!.Value).Distinct().ToArray();
            }

            if (first is null || ReadEntryCall(tail, [], inputs) is not { } finish)
            {
                return null;
            }

            int[] saved = (finish.SavedInputs ?? []).Select(move => move.Source).Distinct().Union(kept).ToArray();
            bool extractTail = directHead >= 0 && saved.Contains(listInput) && !saved.Contains(directHead)
                && first.Arguments.OfType<Expr.Variable>().Any(argument => argument.Name == inputs[directHead])
                && !first.Arguments.OfType<Expr.Variable>().Any(argument => argument.Name == inputs[listInput]);
            if (extractTail)
            {
                inputs = (string[])inputs.Clone();
                inputs[listInput] = inputs[directHead];
                inputs[directHead] = VariableScopeNames.Wildcard;
            }

            return ReadEntryCall(first, inputs) is { } start
                ? new(
                    finish,
                    saved,
                    null,
                    tuple,
                    false,
                    HeadCall: new(
                        start,
                        resultSource,
                        kept,
                        extractTail
                    )
                )
                : null;
        }

        private void EmitComputedConsHead(
            ConsCallResult result,
            ConsHeadCall head,
            int live,
            Action? emitBindings,
            int listInput,
            BeamSourceLocation? previous,
            bool onlyTail = false
        )
        {
            int[] saved = result.Saved;
            var tail = result.Call;
            int resultSlot = Array.FindLastIndex(saved, source => !head.Kept.Contains(source));
            bool dedicatedSlot = resultSlot < 0;
            if (dedicatedSlot)
            {
                resultSlot = saved.Length;
            }

            int frame = saved.Length + (dedicatedSlot ? 1 : 0);
            EmitFrameAllocation(live, frame);
            if (dedicatedSlot)
            {
                EmitFrameInitialization(resultSlot, frame);
            }

            if (!head.ExtractTail)
            {
                emitBindings?.Invoke();
            }

            for (int slot = 0; slot < saved.Length; slot++)
            {
                int source = saved[slot];
                if (!head.ExtractTail || source != listInput)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        source,
                        YRegisterTag,
                        slot
                    );
                }
            }

            if (onlyTail)
            {
                owner.Op(GetTail, XRegisterTag, listInput);
                owner.Operand(YRegisterTag, Array.IndexOf(saved, listInput));
            }
            else if (head.ExtractTail)
            {
                owner.EmitListParts(
                    listInput,
                    XRegisterTag,
                    listInput,
                    YRegisterTag,
                    Array.IndexOf(saved, listInput)
                );
            }

            if (head.DeferredArgument is { } deferred)
            {
                owner.EmitTuplePart(deferred.Register, deferred.Field, 0);
            }

            EmitEntryCall(head.Call, previous);
            int trimmed = head.Kept.Select(source => Array.IndexOf(saved, source)).Append(resultSlot).Min();
            var moves = (tail.SavedInputs ?? []).Select(move =>
                (move.Destination, Slot: Array.IndexOf(saved, move.Source))).ToArray();
            bool swap = moves.Contains((0, resultSlot));
            bool hasFirstArgument = false;
            foreach (var (destination, slot) in moves)
            {
                if (destination == 0)
                {
                    hasFirstArgument = true;
                    if (!swap)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            slot,
                            XRegisterTag,
                            tail.Call.Arguments.Count
                        );
                    }
                }
                else
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        slot,
                        XRegisterTag,
                        destination
                    );
                }
            }

            if (swap)
            {
                owner.Op(Swap, YRegisterTag, resultSlot);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    resultSlot
                );
            }

            if (trimmed != 0)
            {
                owner.Op(TrimFrame, BeamWire.UnsignedTag, trimmed);
                owner.Operand(BeamWire.UnsignedTag, frame - trimmed);
            }

            if (!swap && hasFirstArgument)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    tail.Call.Arguments.Count,
                    XRegisterTag,
                    0
                );
            }

            owner.EmitOrderedTailMoves(tail.Moves, tail.Constants);
            owner.EmitCallLine(tail.Call, CallLocation(head.Call.Call, location));
            Call(tail.Module, tail.Call.Function, tail.Call.Arguments.Count);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords + (result.Tuple?.HeapWords ?? 0));
            owner.Operand(BeamWire.UnsignedTag, 1);

            if (result.Tuple is { } tuple)
            {
                owner.EmitTupleHeader(XRegisterTag, tuple.Operands.Length, tuple.Register);
                foreach (var (source, constant) in tuple.Operands)
                {
                    if (source is int register)
                    {
                        int slot = register == head.ResultSource ? resultSlot : Array.IndexOf(saved, register);
                        owner.Operand(YRegisterTag, slot - trimmed);
                    }
                    else
                    {
                        owner.LiteralOperand(constant!);
                    }
                }

                owner.Op(PutList, XRegisterTag, tuple.Register);
            }
            else
            {
                owner.Op(PutList, YRegisterTag, resultSlot - trimmed);
            }

            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame - trimmed);
        }
    }
}
