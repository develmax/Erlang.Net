using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNestedPairPartition(FunctionDefinition function, int failure)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [AliasPattern retained], Tail: Pattern.Variable firstTail },
                            Pattern.Variable oldLeft, Pattern.Variable oldRight],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable next, Expr.Variable same,
                            Expr.List { Items: [Expr.Variable original], Tail: Expr.Variable previous }]
                    } keep
                },
                {
                    Guard: null, Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Variable key, AliasPattern nested] }],
                        Tail: Pattern.Variable secondTail
                    }, Pattern.Variable left, Pattern.Variable right],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest,
                            Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable leftTail },
                            Expr.List
                        {
                            Items: [Expr.Tuple { Items: [Expr.Variable outer, Expr.Tuple { Items: [Expr.Variable inner, Expr.Literal replacement] }] }],
                            Tail: Expr.Variable rightTail
                        }]
                    } replace
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [], Tail: null } or Pattern.Literal { Value: Nil },
                        Pattern.Variable resultLeft, Pattern.Variable resultRight],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Call { Arguments: [Expr.Variable first] } finishLeft,
                          Expr.Call { Arguments: [Expr.Variable second] } finishRight]
                    }
                }
                ]
                || !TryReadPatternAlias(retained, out var row, out var rowShape)
                || rowShape is not Pattern.Tuple
                {
                    Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Tuple
                    { Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Literal { Value: Atom tag }] }]
                }
                || !TryReadPatternAlias(nested, out var pair, out var pairShape)
                || pairShape is not Pattern.Tuple { Items: [Pattern.Variable name, Pattern.Variable { Name: VariableScopeNames.Wildcard }] }
                || !DistinctBindings(
                    firstTail,
                    oldLeft,
                    oldRight,
                    row
                ) || !DistinctBindings(
                    secondTail,
                    left,
                    right,
                    key,
                    name,
                    pair
                )
                || !DistinctBindings(resultLeft, resultRight)
                || next.Name != firstTail.Name || oldLeft.Name != same.Name || original.Name != row.Name || previous.Name != oldRight.Name
                || rest.Name != secondTail.Name || item.Name != pair.Name || leftTail.Name != left.Name || rightTail.Name != right.Name
                || outer.Name != key.Name || inner.Name != name.Name || replace.Function != function.Name || keep.Function != function.Name
                || first.Name != resultLeft.Name || second.Name != resultRight.Name
                || !TryResolveOrdinaryCallTarget(finishLeft, out var leftModule) || !TryResolveOrdinaryCallTarget(finishRight, out var rightModule)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            // Both clauses demand the same nested product. A shape miss
            // bypasses both. Only the tag test can enter the second arm.
            int other = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleShapeTest(
                XRegisterTag,
                3,
                2,
                failure
            );
            owner.EmitTuplePart(3, 1, 5);
            EmitTupleShapeTest(
                XRegisterTag,
                5,
                2,
                failure
            );
            owner.EmitTuplePart(5, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(tag);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 5);
            Link(3, 2);
            Continue();
            Mark(other);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2 * (ConsHeapWords + 2 + 1));
            owner.Operand(BeamWire.UnsignedTag, 6);
            owner.EmitTuplePart(5, 0, 0);
            owner.EmitTuplePart(3, 0, 3);
            Link(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(replacement.Value);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            Link(0, 2);
            Continue();
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(finishLeft, location);
            Call(leftModule, finishLeft.Function, 1);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitCallLine(finishRight, CallLocation(finishLeft, location));
            Call(rightModule, finishRight.Function, 1);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;

            void Link(int head, int accumulator)
            {
                owner.Op(PutList, XRegisterTag, head);
                owner.Operand(XRegisterTag, accumulator);
                owner.Operand(XRegisterTag, accumulator);
            }

            void Continue()
            {
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    0
                );
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, function.Arity);
                owner.Operand(LabelTag, entry);
            }
        }

        private bool TryEmitPairWorklist(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable tested] } predicate,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Variable done },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Pattern.Tuple { Items: [Pattern.Variable head, Pattern.Variable rest] },
                                    Value: Expr.Call { Arguments: [Expr.Variable source] } take
                                } match,
                                    Expr.Match
                                {
                                    Pattern: Pattern.Variable next,
                                    Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable seed] } step
                                },
                                    Expr.Match
                                {
                                    Pattern: Pattern.Variable values,
                                    Value: Expr.Call { Arguments: [Expr.Variable item] } expand
                                },
                                    Expr.Match
                                {
                                    Pattern: Pattern.Variable pending,
                                    Value: Expr.Call { Arguments: [Expr.Variable changes, Expr.Variable updated, Expr.Variable tail] } merge
                                },
                                    Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rows, Expr.Variable accumulator] } recur
                                ]
                            }
                        }
                        ]
                    } decision
                }] || !DistinctBindings(
                    input,
                    state,
                    head,
                    rest,
                    next,
                    values,
                    pending
                )
                || tested.Name != input.Name || done.Name != state.Name || source.Name != input.Name
                || first.Name != head.Name || seed.Name != state.Name || item.Name != head.Name
                || changes.Name != values.Name || updated.Name != next.Name || tail.Name != rest.Name
                || rows.Name != pending.Name || accumulator.Name != next.Name || recur.Function != function.Name
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !TryResolveOrdinaryCallTarget(predicate, out var predicateModule)
                || !TryResolveOrdinaryCallTarget(take, out var takeModule) || !TryResolveOrdinaryCallTarget(step, out var stepModule)
                || !TryResolveOrdinaryCallTarget(expand, out var expandModule) || !TryResolveOrdinaryCallTarget(merge, out var mergeModule))
            {
                return false;
            }

            int finished = Label();
            int more = Label();
            int badPair = Label();
            int badPredicate = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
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
            owner.EmitCallLine(predicate, location);
            Call(predicateModule, predicate.Function, 1);
            owner.EmitAtomSelection(
                0,
                badPredicate,
                ErlangBooleanAtoms.False,
                more,
                ErlangBooleanAtoms.True,
                finished
            );
            Mark(finished);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(3);
            Mark(more);
            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitFrameInitialization(2, 3);
            var current = CallLocation(predicate, location);
            Invoke(take, takeModule);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                badPair
            );
            // The input dies at take. Keep its first component in the
            // vacated slot. The second replaces the consumed accumulator.
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            TrimConsumedInput(2);
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            Invoke(step, stepModule);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            Invoke(expand, expandModule);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            TrimConsumedInput(1);
            Invoke(merge, mergeModule);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 1);
            Mark(badPair);
            owner.EmitLine(match.SourceLine == 0 ? CallLocation(take, location) : new BeamSourceLocation(match.PreprocessorFile, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);
            EmitBooleanCaseFailure(badPredicate, CaseSourceLocation(decision));

            return true;

            void Invoke(Expr.Call operation, string? module)
            {
                owner.EmitCallLine(operation, current);
                Call(module, operation.Function, operation.Arguments.Count);
                current = CallLocation(operation, current);
            }
        }

        private void TrimConsumedInput(int remaining)
        {
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, remaining);
        }

        private bool TryEmitCountedPairFold(FunctionDefinition function)
        {
            if (function.Arity != 3 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null
                || function.Clauses is not
                [
                {
                    Patterns: [Pattern.Literal { Value: Integer stop }, Pattern.Variable rest, Pattern.Variable result],
                    Guard: null,
                    Body: Expr.Tuple { Items: [Expr.Variable output, Expr.Variable suffix] }
                },
                {
                    Patterns: [Pattern.Variable count, Pattern.Variable input, Pattern.Variable acc],
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable item, Pattern.Variable tail] },
                            Value: Expr.Call { Arguments: [Expr.Variable source] } producer
                        },
                                Expr.Call
                        {
                            Arguments: [
                                        Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable previousCount,
                                Right: Expr.Literal { Value: Integer step }
                            } decrement,
                                        Expr.Variable next,
                                        Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable prior }
                                    ]
                        } loop
                            ]
                    }
                }
                ]
                || !DistinctBindings(rest, result) || output.Name != result.Name || suffix.Name != rest.Name
                || !DistinctBindings(
                    count,
                    input,
                    acc,
                    item,
                    tail
                )
                || previousCount.Name != count.Name || source.Name != input.Name || next.Name != tail.Name
                || value.Name != item.Name || prior.Name != acc.Name || !HasOrdinaryClosedTryTarget(loop)
                || loop.Function != function.Name || !HasOrdinaryClosedTryTarget(producer)
                || !HasFixedTupleCallResult(producer, 2) && !ReturnsTuple(
                    producer,
                    2,
                    [],
                    exact: true
                ))
            {
                return false;
            }

            // The producer has a pair on every normal return. Both projections
            // are total, so neither needs a stack home across the subtraction.
            bool integer = owner.HasIntegerEntryFact((function.Name, function.Arity), 0)
                || stop.Value.IsZero && step.Value.IsOne && owner.HasIntegerPairCounterEntry(function);
            int more = Label();
            owner.Op(ExactEqualTest, LabelTag, more);
            if (integer)
            {
                owner.EmitTypedRegister(0, IntegerTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.LiteralOperand(stop);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 2), (XRegisterTag, 1));
            owner.instructions.WriteByte(Return);
            Mark(more);

            const int liveAcrossCall = 2;
            EmitFrameAllocation(function.Arity, liveAcrossCall);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitCallLine(producer, location);
            owner.EmitFieldCall(1, entries[(producer.Function, 1)]);

            var previous = CallLocation(producer, location);
            owner.EmitArithmeticLine(decrement.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, decrement.Operator, 2));
            if (integer)
            {
                owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, 1);
            }

            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.Op(PutList, XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entries[(function.Name, function.Arity)]);
            owner.Operand(BeamWire.UnsignedTag, liveAcrossCall);

            return true;
        }

        private bool TryEmitCountedListPairAccumulator(FunctionDefinition function)
        {
            if (TryEmitCountedPairFold(function))
            {
                return true;
            }

            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [], Tail: null } or Pattern.Literal { Value: Nil }, ..] and var emptyArguments,
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable unsorted] } finish,
                            Expr.Variable finalCount]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }, ..] and var arguments,
                    Body: Expr.Sequence { Items: var body }
                }
                ]
                || arguments.Count is not (3 or 4) || emptyArguments.Count != arguments.Count
                || emptyArguments[^2] is not Pattern.Variable emptyItems || emptyItems.Name != unsorted.Name
                || emptyArguments[^1] is not Pattern.Variable emptyCount || emptyCount.Name != finalCount.Name
                || !DistinctBindings(emptyItems, emptyCount)
                || arguments[^2] is not Pattern.Variable items || arguments[^1] is not Pattern.Variable count
                || !TryResolveOrdinaryCallTarget(finish, out string? finishModule)
                || finishModule is not (null or ListModuleNames.Module)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int finalEntry = 0;
            if (finishModule is null && !entries.TryGetValue((finish.Function, 1), out finalEntry))
            {
                return false;
            }

            bool withCallback = arguments.Count == 4;
            var callback = withCallback ? arguments[1] as Pattern.Variable : null;
            if (withCallback && (callback is null || emptyArguments[1] is not Pattern.Variable emptyCallback
                    || emptyCallback.Name == emptyItems.Name || emptyCallback.Name == emptyCount.Name)
                || body.Count != (withCallback ? 3 : 2)
                || body[^2] is not Expr.Match
                {
                    Pattern: Pattern.Tuple { Items: [Pattern.Variable encoded, Pattern.Variable encodedCount] },
                } pairMatch
                || body[^1] is not Expr.Call { Module: null, DynamicRemote: false } recur
                || recur.Function != function.Name || recur.Arguments.Count != function.Arity
                || recur.Arguments[0] is not Expr.Variable tail || tail.Name != rest.Name
                || recur.Arguments[^2] is not Expr.List { Items: [Expr.Variable newItem], Tail: Expr.Variable oldItems }
                || newItem.Name != encoded.Name || oldItems.Name != items.Name
                || recur.Arguments[^1] is not Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Variable oldCount, Right: Expr.Variable newCount
                } sum || oldCount.Name != count.Name || newCount.Name != encodedCount.Name
                || !DistinctBindings(
                    head,
                    rest,
                    items,
                    count,
                    encoded,
                    encodedCount
                )
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (_, call) =>
                    ReferenceEquals(call, recur) || call.Arguments[^1] is Expr.Literal { Value: Integer or FloatTerm }
                ))
            {
                return false;
            }

            int encodeEntry = 0;
            string? encodeModule = null;
            Expr.Call? encode = null;
            Expr.Case? enumeration = null;
            Term optionValue = Nil.Value;
            string source;
            if (pairMatch.Value is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable input, var options] } direct)
            {
                if (!AttributeLiteral.TryNormalizeConstant(options, out optionValue)
                    || !TryResolveOrdinaryCallTarget(direct, out encodeModule))
                {
                    return false;
                }

                encode = direct;
                source = input.Name;
                if (encodeModule is null)
                {
                    if (!entries.TryGetValue((encode.Function, 2), out encodeEntry)
                        || !ProducesNumericPair(encode) && (withCallback || !ReturnsTuple(
                            encode,
                            2,
                            [],
                            exact: true
                        )))
                    {
                        return false;
                    }
                }
                else if (withCallback || finishModule != ListModuleNames.Module || finish.Function != ListModuleNames.Reverse)
                {
                    return false;
                }
            }
            else if (!withCallback && CanEmitClosedTryTuple(function) && pairMatch.Value is Expr.Case choice
                && ReadRequiredPairEnumeration(choice, head.Name, new HashSet<string>(StringComparer.Ordinal)
                    { head.Name, rest.Name, items.Name, count.Name }) is { } producer
                && producer.Branches.All(branch => HasOrdinaryClosedTryTarget(branch.Call)))
            {
                enumeration = choice;
                source = head.Name;
            }
            else
            {
                return false;
            }

            Expr.Apply? apply = null;
            Atom? selector = null;
            if (withCallback)
            {
                if (recur.Arguments[1] is not Expr.Variable callbackArgument || callbackArgument.Name != callback!.Name
                    || body[0] is not Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable payload, Pattern.Variable { Name: VariableScopeNames.Wildcard }] },
                        Value: Expr.Apply
                        {
                            Function: Expr.Variable usedCallback,
                            Arguments: [Expr.Literal { Value: Atom field }, Expr.Variable selected, var context]
                        } applyCall
                    }
                    || !AttributeLiteral.TryNormalizeConstant(context, out Term contextValue) || contextValue is not Nil
                    || !DistinctBindings(
                        head,
                        rest,
                        items,
                        count,
                        encoded,
                        encodedCount,
                        callback,
                        payload
                    )
                    || usedCallback.Name != callback.Name || selected.Name != head.Name || source != payload.Name)
                {
                    return false;
                }

                apply = applyCall;
                selector = field;
            }
            else if (source != head.Name)
            {
                return false;
            }

            // The closed loop starts with literal nonnegative counts and adds only proven lengths.
            bool naturalCounts = !withCallback && encodeModule is null && encode is not null
                && (InferPairFacts(encode) & PairFacts.Length) != 0
                && HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (_, call) => ReferenceEquals(call, recur)
                        || call.Arguments[^1] is Expr.Literal { Value: Integer seed } && seed.Value.Sign >= 0
                );
            int arity = function.Arity;
            int failure = owner.nextLabel - 2;
            int empty = Label();
            int badMatch = withCallback || encodeModule is not null ? Label() : 0;

            owner.Op(IsNonemptyList, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(arity, arity);
            Save(arity - 1, 1);
            Save(arity - 2, 2);
            if (withCallback)
            {
                Save(1, 3);
            }

            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, withCallback ? 1 : 0);
            owner.Operand(YRegisterTag, 0);
            BeamSourceLocation previous = location;
            if (apply is not null)
            {
                owner.EmitConstant(Nil.Value, 2);
                Restore(3, 3);
                owner.EmitConstant(selector!, 0);
                owner.EmitArithmeticLine(apply.SourceLine, ref previous);
                owner.Op(CallFun, BeamWire.UnsignedTag, 3);
                EmitTupleShapeTest(
                    XRegisterTag,
                    0,
                    2,
                    badMatch
                );
                owner.EmitTuplePart(0, 0, 0);
            }

            (int Label, Expr.Call Call, List<Atom> Tags)? rejected = null;
            if (encode is not null)
            {
                owner.EmitConstant(optionValue, 1);
                owner.EmitCallLine(encode, previous);
                if (encodeModule is null)
                {
                    owner.EmitFieldCall(2, encodeEntry);
                }
                else
                {
                    Call(encodeModule, encode.Function, 2);
                    EmitTupleShapeTest(
                        XRegisterTag,
                        0,
                        2,
                        badMatch
                    );
                }
                previous = CallLocation(encode, previous);
            }
            else
            {
                rejected = EmitDeferredEnum(enumeration!, Label(), -1);
            }

            owner.EmitTuplePart(0, 1, 1);
            owner.EmitArithmeticLine(sum.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, sum.Operator, 2));
            if (naturalCounts)
            {
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    lower: 0,
                    registerTag: YRegisterTag
                );
                owner.EmitTypedRegister(1, IntegerTypeBits, lower: 0);
            }
            else
            {
                owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
                if (encode is null)
                {
                    owner.EmitTypedRegister(1, NumberTypeBits);
                }
                else if (encodeModule is null)
                {
                    EmitNumericPairLength(1, encode);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }
            }

            owner.Operand(XRegisterTag, 1);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, withCallback ? 2 : 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                arity - 1
            );
            if (withCallback)
            {
                Restore(3, 1);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }

            Restore(0, 0);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, arity);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, arity);

            if (rejected is { } error)
            {
                Mark(error.Label);
                EmitTaggedExit(
                    error.Call,
                    error.Tags,
                    location,
                    framed: true,
                    frameSlots: arity
                );
            }

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(arity, 1);
            Save(arity - 1, 0);
            owner.MoveToX0(XRegisterTag, arity - 2);
            owner.EmitCallLine(finish, location);
            if (finishModule is null)
            {
                owner.EmitFieldCall(1, finalEntry);
            }
            else
            {
                Call(finishModule, finish.Function, 1);
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(1);

            if (badMatch != 0)
            {
                Mark(badMatch);
                owner.EmitArithmeticLine(apply?.SourceLine ?? pairMatch.SourceLine, ref previous);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;

            void Save(int source, int target) => owner.MoveRegister(
                XRegisterTag,
                source,
                YRegisterTag,
                target
            );

            void Restore(int source, int target) => owner.MoveRegister(
                YRegisterTag,
                source,
                XRegisterTag,
                target
            );
        }
    }
}
