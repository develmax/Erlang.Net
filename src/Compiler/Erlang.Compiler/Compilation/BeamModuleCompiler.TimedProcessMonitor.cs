using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A select_tuple_arity may replace the shape tests only when all
        // successful constructor exits agree on their first field per arity.
        // Traverse tail calls, including mutual receive loops, once per MFA.
        private bool ProvesAlternativeTags(Expr.Call selector, params (int Width, Atom Name)[] required)
        {
            var actual = new Dictionary<int, Atom>();
            var seen = new HashSet<(string Name, int Arity)>();

            return Visit(selector) && required.All(item =>
                actual.TryGetValue(item.Width, out var tag) && tag.Equals(item.Name));

            bool Visit(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom name }, ..] } tuple:
                        return actual.TryAdd(tuple.Items.Count, name) || actual[tuple.Items.Count].Equals(name);
                    case Expr.Sequence { Items: [.., var last] }:
                        return Visit(last);
                    case Expr.Case branch:
                        return branch.Clauses.All(arm => Visit(arm.Body));
                    case Expr.Receive receive:
                        return receive.Clauses.All(arm => Visit(arm.Body)) && (receive.After is null || Visit(receive.After));
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var signature = (call.Function, call.Arguments.Count);

                        return !owner.IsDeclaredNative(signature) && localFunctions.TryGetValue(signature, out var target)
                            && !target.IsInlineFailure && (!seen.Add(signature) || target.Clauses.All(arm => Visit(arm.Body)));
                    default:
                        return false;
                }
            }
        }

        private sealed record PhaseCall(Expr.Call Call, Term Mode);
        private sealed record ConditionalObservation(
            Atom Outer,
            Atom Inner,
            Atom Test,
            Expr.Call Notify
        );
        private sealed record ConditionalExpansion(
            Atom Outer,
            Atom Inner,
            Atom Test,
            Atom Tag,
            Term Initial,
            Expr.Call Expand
        );

        private bool TryEmitPairedStateChoices(FunctionDefinition function, Clause clause)
        {
            if (!owner.ReceiveOptimizationEnabled || clause is not
                {
                    Patterns: [Pattern.Variable key, Pattern.Variable parent, Pattern.Variable size, Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call start, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom shortTag }, Pattern.Variable doneState] }],
                            Body: var done
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom longTag }, Pattern.Literal { Value: Atom direct },
                                        Pattern.Variable ignored, Pattern.Variable directState]
                            }], Body: var immediate
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom sameLong }, Pattern.Literal { Value: Atom guarded },
                                        Pattern.Variable data, Pattern.Variable kept]
                            }], Body: Expr.Sequence { Items: [Expr.Receive pending, Expr.Call report, var completed] }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom mediumTag }, Pattern.Variable payload, Pattern.Variable current]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Call announce, Expr.Match { Pattern: Pattern.Variable next, Value: Expr.Case expand },
                                        Expr.Case
                                {
                                    Value: Expr.Call finish, Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom tagA }, Pattern.Variable why,
                                                            Pattern.Variable itemA, Pattern.Variable stateA]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [Expr.Call handleA, Expr.Tuple
                                            {
                                                Items: [Expr.Binary
                                                {
                                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable source,
                                                    Right: Expr.Literal compare
                                                }, Expr.Variable retained]
                                            }]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom tagB }, Pattern.Variable itemB, Pattern.Variable stateB]
                                        }],
                                        Body: Expr.Sequence { Items: [Expr.Call handleB, var last] }
                                    }]
                                }]
                            }
                        }]
                    }
                } || !longTag.Equals(sameLong) || direct.Equals(guarded)
                || ReadPhase(start, state) is not { } opening || ReadPhase(finish, next) is not { } closing
                || !ProvesAlternativeTags(
                    start,
                    (2, shortTag),
                    (3, mediumTag),
                    (4, longTag)
                ) || !ProvesAlternativeTags(finish, (3, tagB), (4, tagA)))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, doneState]) || !DistinctBindings([.. inputs, directState])
                || !IsWildcard(ignored) && !DistinctBindings([.. inputs, ignored, directState])
                || !DistinctBindings([.. inputs, data, kept]) || !DistinctBindings([.. inputs, payload, current, next])
                || !DistinctBindings([.. inputs, payload, current, next, why, itemA, stateA])
                || !DistinctBindings([.. inputs, payload, current, next, itemB, stateB])
                || source.Name != why.Name || retained.Name != stateA.Name
                || ReadPair(done, doneState) is not { } shortResult
                || ReadPair(immediate, directState) is not { } directResult
                || ReadPair(completed, kept) is not { } guardedResult || ReadPair(last, stateB) is not { } normalResult
                || !Accepts(
                    report,
                    key,
                    data,
                    kept
                ) || !Accepts(announce, payload, current)
                || !Accepts(
                    handleA,
                    key,
                    itemA,
                    stateA
                ) || !Accepts(handleB, itemB, stateB)
                || ReadObservation() is not { } observation || ReadExpansion() is not { } expansion)
            {
                return false;
            }

            int domain = ReadForwardedInputKinds(function, 0);
            if (domain != ProperListTypeBits)
            {
                return false;
            }

            // Three parameters survive the first call. Reserve only two more
            // slots for the message and state on the nonterminal branch.
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 2);
            for (int index = 2; index >= 0; index--)
            {
                SaveOutgoingX(index, 4 - index);
            }
            for (int index = 3; index > 0; index--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    index,
                    XRegisterTag,
                    index + 1
                );
            }
            owner.EmitConstant(opening.Mode, 1);
            var beginAt = EmitBranchCall(opening.Call, location);

            int longArm = Label();
            int mediumArm = Label();
            int shortArm = Label();
            int invalidBegin = Label();
            int invalidEnd = Label();
            EmitKnownTupleWidths(invalidBegin, [(2, shortArm), (3, mediumArm), (4, longArm)]);
            Mark(longArm);
            owner.EmitTuplePart(0, 1, 1);
            SaveField(2, 3);
            SaveField(3, 2);
            int early = Label();
            int scan = Label();
            var selections = new[] { (Tag: direct, Label: early), (Tag: guarded, Label: scan) };
            owner.EmitMembershipSelect(
                1,
                invalidBegin,
                selections.OrderBy(choice => choice.Tag, AtomDispatchOrder).Select(choice => ((Term)choice.Tag, choice.Label))
            );
            Mark(early);
            ReturnPair(directResult, 2, 5);
            EmitObservation(observation, scan, beginAt);
            for (int index = 2; index >= 0; index--)
            {
                ReloadOutgoingY(4 - index, index);
            }
            RetainState(4);
            EmitBranchCall(report, beginAt);
            ReturnPair(guardedResult, 0, 1);

            Mark(mediumArm);
            SaveField(1, 1);
            SaveField(2, 0);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            var announced = EmitBranchCall(announce, beginAt);
            EmitExpansion(expansion, announced);
            ReloadOutgoingY(3, 2);
            owner.EmitConstant(closing.Mode, 1);
            ReloadOutgoingY(2, 3);
            EmitFrameInitialization(2, 4);
            ReloadOutgoingY(4, 0);
            var endAt = EmitBranchCall(closing.Call, announced);

            int compareResult = Label();
            int simple = Label();
            EmitTwoArities(
                3,
                simple,
                4,
                compareResult,
                invalidEnd
            );
            Mark(compareResult);
            SaveField(1, 3);
            owner.EmitTuplePart(0, 2, 1);
            SaveField(3, 2);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(4, 0);
            RetainState(3);
            EmitBranchCall(handleA, endAt);
            EmitOwnedRecordHeap(3, 0);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(compare.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(2);

            Mark(simple);
            owner.EmitTuplePart(0, 1, 1);
            SaveField(2, 4);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(4, 1);
            EmitBranchCall(handleB, endAt);
            ReturnPair(normalResult, 4, 5);

            Mark(shortArm);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(shortResult);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(5);
            EndCase(invalidEnd, endAt);
            EndCase(invalidBegin, beginAt);

            return true;

            PhaseCall? ReadPhase(Expr.Call call, Pattern.Variable input) =>
                call is
                {
                    DynamicRemote: false, Module: null,
                    Arguments: [Expr.Variable id, var phase, Expr.Variable ancestor, Expr.Variable minimum, Expr.Variable from]
                } && id.Name == key.Name && ancestor.Name == parent.Name && minimum.Name == size.Name
                && input.Name == from.Name && entries.ContainsKey((call.Function, 5))
                && TryFoldSourceConstant(phase, out var mode) ? new(call, mode) : null;

            static Term? ReadPair(Expr expression, Pattern.Variable input) =>
                expression is Expr.Tuple { Items: [var first, Expr.Variable second] }
                && second.Name == input.Name && TryFoldSourceConstant(first, out var result) ? result : null;

            bool Accepts(Expr.Call call, params Pattern.Variable[] parameters) =>
                TryResolveOrdinaryCallTarget(call, out _) && MatchesVariables(call.Arguments, parameters);

            ConditionalObservation? ReadObservation()
            {
                if (pending is not
                    {
                        Timeout: Expr.Literal { Value: Integer timeout }, After: { } empty,
                        Clauses: [{ Guard: null, Patterns: [AliasPattern alias], Body: Expr.Call notify }]
                    } || !timeout.Value.IsZero || !TryFoldSourceConstant(empty, out _)
                    || !TryReadPatternAlias(alias, out var message, out var shape)
                    || shape is not Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom outer }, Pattern.Variable id,
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom inner }, Pattern.Literal { Value: Atom phase }, var any] }]
                    }
                    || id.Name != key.Name || !IsWildcard(any) || !DistinctBindings([.. inputs, data, kept, message])
                    || !Accepts(notify, message, kept))
                {
                    return null;
                }

                return new(
                    outer,
                    inner,
                    phase,
                    notify
                );
            }

            ConditionalExpansion? ReadExpansion()
            {
                if (expand is not
                    {
                        Value: Expr.Variable input, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom outer }, var any,
                                        Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom inner }, Pattern.Literal { Value: Atom phase },
                                                Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable unused] }]
                                }]
                            }],
                            Body: Expr.Call { Arguments: [Expr.Variable id, var initial, Expr.Variable prior] } nested
                        },
                        { Guard: null, Patterns: [var fallback], Body: Expr.Variable unchanged }]
                    }
                    || input.Name != payload.Name || !IsWildcard(any) || !IsWildcard(fallback)
                    || !IsWildcard(unused) && !DistinctBindings([.. inputs, payload, current, next, unused])
                    || unchanged.Name != current.Name || id.Name != key.Name || prior.Name != current.Name
                    || !TryResolveOrdinaryCallTarget(nested, out _) || !TryFoldSourceConstant(initial, out var value))
                {
                    return null;
                }

                return new(
                    outer,
                    inner,
                    phase,
                    tag,
                    value,
                    nested
                );
            }

            void SaveField(int field, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, slot);
            }

            void RetainState(int removed)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(removed, 5 - removed);
            }

            void ReturnPair(Term tag, int slot, int frame)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, slot);
                owner.EmitFrameReturn(frame);
            }

            void EndCase(int failed, BeamSourceLocation at)
            {
                Mark(failed);
                owner.EmitLine(at);
                owner.Op(CaseEnd, XRegisterTag, 0);
            }
        }

        private void EmitKnownTupleWidths(int failure, IReadOnlyList<(int Width, int Destination)> widths)
        {
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2 * widths.Count);
            foreach (var (width, destination) in widths)
            {
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.Operand(LabelTag, destination);
            }
        }

        private void EmitObservation(ConditionalObservation plan, int scan, BeamSourceLocation previous)
        {
            int skip = Label();
            int empty = Label();
            int resume = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                plan.Outer,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            EmitDetailRecordTest(
                2,
                3,
                plan.Inner,
                skip
            );
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitAtomTest(2, plan.Test.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(4, ProperListTypeBits, registerTag: YRegisterTag);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(2, 1);
            EmitBranchCall(plan.Notify, previous);
            JumpTo(resume);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(empty);
            owner.instructions.WriteByte(ReceiveTimeout);
            Mark(resume);
        }

        private void EmitExpansion(ConditionalExpansion plan, BeamSourceLocation previous)
        {
            int unchanged = Label();
            int resume = Label();
            owner.EmitRecordTest(
                unchanged,
                YRegisterTag,
                1,
                plan.Outer,
                3
            );
            owner.EmitTuplePart(
                1,
                2,
                0,
                YRegisterTag
            );
            EmitDetailRecordTest(
                0,
                3,
                plan.Inner,
                unchanged
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitAtomTest(1, plan.Test.Name, unchanged);
            owner.EmitTuplePart(0, 2, 0);
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                unchanged
            );
            owner.EmitConstant(plan.Initial, 1);
            ReloadOutgoingY(0, 2);
            EmitFrameInitialization(0, 2);
            ReloadOutgoingY(4, 0);
            EmitBranchCall(plan.Expand, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            JumpTo(resume);
            Mark(unchanged);
            ReloadOutgoingY(0, 4);
            Mark(resume);
        }

        // Follow only unchanged arguments, non-negative additions and
        // constructions whose normal result has a proper list spine.
        private int ReadForwardedInputKinds(FunctionDefinition function, int argument)
        {
            int kinds = 0;
            var seen = new HashSet<(string Name, int Arity, int Argument)>();

            return Prove(function, argument) ? kinds : 0;

            bool Prove(FunctionDefinition target, int index)
            {
                if (target.IsInlineFailure || owner.IsDeclaredNative((target.Name, target.Arity)))
                {
                    return false;
                }

                if (!seen.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    Expr value = call.Arguments[index];
                    switch (value)
                    {
                        case Expr.Literal { Value: Atom }:
                            kinds |= AtomTypeBits;

                            return true;
                        case Expr.Literal { Value: Integer number } when number.Value.Sign >= 0:
                            kinds |= IntegerTypeBits;

                            return true;
                        case Expr.Literal { Value: Nil }:
                        case Expr.List { Tail: null }:
                        case Expr.Binary { Operator: ErlangOperators.Append, Right: Expr.List { Tail: null } }:
                            kinds |= ProperListTypeBits;

                            return true;
                    }

                    if (caller.Clauses is not [var clause] || !HasUnconditionalParameters(clause)
                        || !HasUnshadowedInvocation(clause, call) || value is not Expr.Variable variable)
                    {
                        return false;
                    }

                    if (clause.Body is Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable next, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus,
                                    Left: Expr.Variable operand, Right: Expr.Literal { Value: Integer delta }
                                }
                            },
                                var continuation]
                        }
                        && next.Name == variable.Name && delta.Value.Sign >= 0
                        && LocalFunctionEntries.Walk(continuation).Any(node => ReferenceEquals(node, call)))
                    {
                        variable = operand;
                    }

                    int source = clause.Patterns.ToList().FindIndex(item =>
                        item is Pattern.Variable binding && binding.Name == variable.Name);

                    return source >= 0 && !IsWildcard((Pattern.Variable)clause.Patterns[source]) && Prove(caller, source);
                }
                );
            }
        }

        private bool TryEmitNumberedListLoop(FunctionDefinition function, Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable prefix, Pattern.Variable index, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable next,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable current,
                                Right: Expr.Literal { Value: Integer delta }
                            } step
                        },
                            Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                        Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable parent,
                                    Right: Expr.List { Items: [Expr.Variable ordinal], Tail: null }
                                } append,
                                        Expr.Variable baseId, Expr.Variable count, Expr.Variable initial]
                            } work,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }, Pattern.Variable again]
                                }], Body: Expr.Call { Module: null, DynamicRemote: false } recur
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Pattern.Variable done]
                                }], Body: Expr.Variable result
                            }]
                        }]
                    }
                } || current.Name != index.Name || ordinal.Name != next.Name || delta.Value.Sign < 0
                || parent.Name != prefix.Name || baseId.Name != prefix.Name || count.Name != index.Name || initial.Name != state.Name
                || !DistinctBindings(
                    prefix,
                    index,
                    state,
                    next,
                    again
                ) || !DistinctBindings(
                    prefix,
                    index,
                    state,
                    next,
                    done
                ) || done.Name != result.Name || recur.Function != function.Name
                || !MatchesVariables(
                    recur.Arguments,
                    prefix,
                    next,
                    again
                ) || !localFunctions.TryGetValue((work.Function, 4), out var producer)
                || producer.IsInlineFailure || owner.IsDeclaredNative((work.Function, 4))
                || !producer.Clauses.All(arm => BooleanPairs(arm.Body))
                || ReadForwardedInputKinds(function, 1) != IntegerTypeBits)
            {
                return false;
            }

            var at = location;
            owner.EmitArithmeticLine(step.SourceLine, ref at);
            EmitCheckedArithmetic(step.Operator, 3);
            owner.EmitTypedRegister(1, IntegerTypeBits, 0);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, 4, ConsHeapWords);
            for (int i = 0; i < 4; i++)
            {
                SaveOutgoingX(3 - i, i);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            for (int i = 1; i < 4; i++)
            {
                ReloadOutgoingY(i, 4 - i);
            }

            EmitFrameInitialization(1, 3);
            EmitBranchCall(work, at);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            int retry = Label();
            owner.EmitAtomTest(1, ErlangBooleanAtoms.True, retry);
            owner.EmitFrameReturn(4);
            Mark(retry);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(3, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entries[(function.Name, 3)]), 3, 4);

            return true;

            static bool BooleanPairs(Expr body) => body switch
            {
                Expr.Sequence { Items: [.., var last] } => BooleanPairs(last),
                Expr.Case choice => choice.Clauses.All(branch => BooleanPairs(branch.Body)),
                Expr.Tuple { Items: [var value, _] } => IsBooleanResult(value) || HasBooleanOperatorResult(value),
                _ => false
            };
        }

        private bool TryEmitSharedEnvelopeAliases(FunctionDefinition function, Clause clause)
        {
            if (!owner.ReceiveOptimizationEnabled || clause is not
                {
                    Patterns: [Pattern.Variable id, Pattern.Variable kind, Pattern.Variable parent, Pattern.Variable count, Pattern.Variable state],
                    Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                        {
                            Guard: null, Patterns: [AliasPattern direct],
                            Body: Expr.Tuple { Items: [var firstTag, Expr.Variable message, Expr.Variable original] }
                        },
                        {
                            Guard: null, Patterns: [AliasPattern complete],
                            Body: Expr.Tuple { Items: [var doneTag, Expr.Call save] }
                        },
                        {
                            Guard: null, Patterns: [AliasPattern other],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match { Pattern: Pattern.Variable updated, Value: Expr.Call change },
                                        Expr.Call { Module: null, DynamicRemote: false } tail]
                            }
                        }]
                    }
                }
                || !TryReadPatternAlias(direct, out var first, out var firstShape)
                || firstShape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom envelope }, Pattern.Variable expected,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable member, var ignored] }]
                }
                || !TryReadPatternAlias(complete, out var second, out var secondShape)
                || secondShape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom sameEnvelope }, Pattern.Variable ancestor,
                        Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom sameTag }, Pattern.Literal { Value: Atom stop },
                                Pattern.Tuple { Items: [Pattern.Variable size, var remainder] }]
                    }]
                }
                || !TryReadPatternAlias(other, out var third, out var thirdShape)
                || thirdShape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom lastEnvelope }, Pattern.Variable identifier,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom alternative }, Pattern.Variable reason] }]
                }
                || !envelope.Equals(sameEnvelope) || !envelope.Equals(lastEnvelope) || !tag.Equals(sameTag)
                || !IsWildcard(ignored) || !IsWildcard(remainder) || expected.Name != id.Name || member.Name != kind.Name
                || ancestor.Name != parent.Name || size.Name != count.Name || message.Name != first.Name || original.Name != state.Name
                || !TryFoldSourceConstant(firstTag, out var accepted) || !TryFoldSourceConstant(doneTag, out var done)
                || !MatchesVariables(
                    save.Arguments,
                    parent,
                    second,
                    state
                ) || !MatchesVariables(
                    change.Arguments,
                    identifier,
                    third,
                    state
                ) || !MatchesVariables(
                    tail.Arguments,
                    id,
                    kind,
                    parent,
                    count,
                    updated
                ) || !TryResolveOrdinaryCallTarget(save, out _) || !TryResolveOrdinaryCallTarget(change, out _)
                || !entries.TryGetValue((tail.Function, 5), out int entry))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. parameters, first]) || !DistinctBindings([.. parameters, second])
                || !DistinctBindings([.. parameters, third, identifier, updated])
                || !IsWildcard(reason) && !DistinctBindings([.. parameters, third, identifier, updated, reason]))
            {
                return false;
            }

            int[] domains = Enumerable.Range(0, parameters.Length - 1)
                .Select(index => ReadForwardedInputKinds(function, index)).ToArray();
            int scan = Label();
            int wide = Label();
            int alternate = Label();
            int narrow = Label();
            int skip = Label();
            int wait = Label();
            EmitBranchFrame(parameters.Length, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                envelope,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTupleArityDispatch(skip, [(2, narrow), (3, wide)], 2);
            Mark(wide);
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 4);
            owner.EmitTuplePart(2, 2, 2);
            owner.EmitAtomTest(3, tag.Name, skip);
            Compare(1, 0, alternate);
            Compare(4, 1, alternate);
            EmitOwnedRecordHeap(4, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(accepted);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(5);

            Mark(alternate);
            owner.EmitAtomTest(4, stop.Name, skip);
            owner.EmitTupleCheck(2, 2, skip);
            owner.EmitTuplePart(2, 0, 2);
            Compare(1, 2, skip);
            Compare(2, 3, skip);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(5, 0);
            EmitBranchCall(save, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(done);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            Mark(narrow);
            owner.EmitTuplePart(2, 0, 2);
            owner.EmitAtomTest(2, alternative.Name, skip);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(0, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 4);
            EmitBranchCall(change, location);
            for (int index = 0; index < 3; index++)
            {
                ReloadOutgoingY(index, 3 - index);
            }
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            ReloadOutgoingY(3, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 5, entry), 5, 4);
            EmitWaitEdges(scan, skip, wait);

            return true;

            void Compare(int input, int index, int failed)
            {
                owner.Op(ExactEqualTest, LabelTag, failed);
                owner.Operand(XRegisterTag, input);
                int slot = parameters.Length - 1 - index;
                int domain = domains[index];
                if (domain == IntegerTypeBits)
                {
                    owner.EmitTypedRegister(
                        slot,
                        IntegerTypeBits,
                        0,
                        registerTag: YRegisterTag
                    );
                }
                else if (domain != 0)
                {
                    owner.EmitTypedRegister(slot, domain, registerTag: YRegisterTag);
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }
            }
        }

        private bool TryEmitThreadedRecordPaths(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            if (recursiveClosure is not null)
            {
                return recursiveClosure.SelfName is null && TryEmitConstructedFinalArgument(clause);
            }

            return TryEmitThreadedRecordAccess(function, clause) || TryEmitRetainedChoiceCalls(function, clause)
                || TryEmitNumberedListLoop(function, clause) || TryEmitSharedEnvelopeAliases(function, clause)
                || TryEmitPairedStateChoices(function, clause);
        }

        // A private state argument can be forwarded through a cycle and
        // selected from the final position of differently sized result tuples.
        // Each node contributes a conjunction of obligations. A back-edge
        // discharges only that node, never a sibling argument or return.
        private bool HasThreadedRecord(FunctionDefinition root, Expr.RecordAccess access)
        {
            var checkedNodes = new HashSet<(string Name, int Arity, bool Result, bool LastField)>();
            bool constructed = false;

            return Check(root, false, false) && constructed;

            bool Check(FunctionDefinition target, bool result, bool lastField)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || target.IsInlineFailure)
                {
                    return false;
                }

                if (!checkedNodes.Add((target.Name, target.Arity, result, lastField)))
                {
                    return true;
                }

                if (result)
                {
                    return target.Clauses.All(arm => Prove(arm.Body, lastField, AtEntry(target, arm)));
                }

                return target.Arity != 0 && HasOnlyLocalCalls(target, target.Arity, AtInvocation);
            }

            Dictionary<string, Func<bool, bool>> AtEntry(FunctionDefinition caller, Clause clause)
            {
                var bindings = new Dictionary<string, Func<bool, bool>>(StringComparer.Ordinal);
                if (clause.Patterns is [.., Pattern.Variable input] && !IsWildcard(input))
                {
                    bindings[input.Name] = last => !last && Check(caller, false, false);
                }

                return bindings;
            }

            Dictionary<string, Func<bool, bool>> Bind(
                Dictionary<string, Func<bool, bool>> scope, Pattern pattern, Expr value
            )
            {
                if (pattern is Pattern.Variable variable && !IsWildcard(variable))
                {
                    return new(scope, StringComparer.Ordinal) { [variable.Name] = last => Prove(value, last, scope) };
                }

                if (pattern is Pattern.Tuple { Items: [.., Pattern.Variable field] } && !IsWildcard(field))
                {
                    return new(scope, StringComparer.Ordinal) { [field.Name] = last => !last && Prove(value, true, scope) };
                }

                return scope;
            }

            bool Prove(Expr expression, bool last, Dictionary<string, Func<bool, bool>> scope)
            {
                switch (expression)
                {
                    case Expr.Variable variable:
                        return scope.TryGetValue(variable.Name, out var proof) && proof(last);
                    case Expr.RecordConstruction record when !last:
                        constructed = true;

                        return record.Definition.Name == access.Name && record.Definition.Fields.Count + 1 == access.Arity;
                    case Expr.RecordUpdate update when !last:
                        // An update returning normally has checked its source.
                        constructed = true;

                        return update.Name == access.Name && update.Arity == access.Arity;
                    case Expr.Tuple { Items.Count: > 0 } tuple when last:
                        return Prove(tuple.Items[^1], false, scope);
                    case Expr.Block block:
                        return Prove(block.Body, last, scope);
                    case Expr.Match assignment:
                        return Prove(assignment.Value, last, scope);
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        foreach (var statement in sequence.Items.SkipLast(1))
                        {
                            if (statement is Expr.Match bind)
                            {
                                scope = Bind(scope, bind.Pattern, bind.Value);
                            }
                        }

                        return Prove(sequence.Items[^1], last, scope);
                    case Expr.Case choice:
                        return choice.Clauses.All(arm => arm.Patterns is [var pattern]
                            && Prove(arm.Body, last, Bind(scope, pattern, choice.Value)));
                    case Expr.Receive receive:
                        return receive.Clauses.All(arm => Prove(arm.Body, last, scope))
                            && (receive.After is null || Prove(receive.After, last, scope));
                    case Expr.Call { DynamicRemote: false, Module: null } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var callee):
                        return Check(callee, true, last);
                    default:
                        return false;
                }
            }

            bool AtInvocation(FunctionDefinition caller, Expr.Call use)
            {
                int seen = 0;
                foreach (var clause in caller.Clauses)
                {
                    if (!Visit(clause.Body, AtEntry(caller, clause)))
                    {
                        return false;
                    }
                }

                // An unhandled binding scope, guard, or pattern expression
                // must not be taken as evidence about the call outside it.
                return seen > 0 && seen == LocalFunctionEntries.ClauseExpressions(caller.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk).Count(node => ReferenceEquals(node, use));

                bool Visit(Expr node, Dictionary<string, Func<bool, bool>> scope)
                {
                    if (ReferenceEquals(node, use))
                    {
                        seen++;

                        return Prove(use.Arguments[^1], false, scope);
                    }

                    switch (node)
                    {
                        case Expr.Fun fun:
                            // No references across a shadowing lambda boundary.
                            return fun.Clauses.All(arm => Visit(arm.Body, new(StringComparer.Ordinal)));
                        case Expr.Sequence sequence:
                            foreach (var part in sequence.Items)
                            {
                                if (!Visit(part, scope))
                                {
                                    return false;
                                }

                                if (part is Expr.Match bind)
                                {
                                    scope = Bind(scope, bind.Pattern, bind.Value);
                                }
                            }

                            return true;
                        case Expr.Case choice:
                            return Visit(choice.Value, scope)
                                && choice.Clauses.All(arm => arm.Patterns is [var pattern]
                                    && Visit(arm.Body, Bind(scope, pattern, choice.Value)));
                        case Expr.Receive receive:
                            return receive.Clauses.All(arm => Visit(arm.Body, scope))
                                && (receive.After is null || Visit(receive.After, scope));
                        case Expr.Try or Expr.Maybe or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension:
                            return true;
                        default:
                            return LocalFunctionEntries.Children(node).All(child => Visit(child, scope));
                    }
                }
            }
        }

        private bool TryEmitThreadedRecordAccess(FunctionDefinition function, Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable key, .., Pattern.Variable state]
                || !DistinctBindings(key, state))
            {
                return false;
            }

            int source = function.Arity - 1;
            if (clause.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Call
                    {
                        Arguments: [
                                Expr.Fun { SelfName: null } callback, Expr.Variable id,
                                Expr.RecordAccess { Value: Expr.Variable carrier } member]
                    } fold,
                        var output]
                }
                && source == 1 && key.Name == id.Name && state.Name == carrier.Name
                && TryResolveOrdinaryCallTarget(fold, out _) && TryFoldSourceConstant(output, out var result)
                && ClosureCaptures.Capture(callback, new Dictionary<string, Term>
                {
                    [key.Name] = Nil.Value,
                    [state.Name] = Nil.Value
                }).Count == 0 && HasThreadedRecord(function, member))
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
                owner.EmitClosureHeap(0, 2, 1);
                EmitGeneralClosure(callback, heapChecked: true, destination: 2);
                owner.EmitTuplePart(1, member.Index, 1);
                owner.Op(Swap, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCall(fold, location);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn();

                return true;
            }

            if (clause.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable updated, Value: Expr.Call { Module: null, DynamicRemote: false } first
                    },
                        Expr.RecordUpdate
                    {
                        Value: Expr.Variable target,
                        Fields: [
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable item, Expr.RecordAccess { Value: Expr.Variable original } prior]
                                } change
                            }]
                    } replacement]
                }
                && !IsWildcard(updated) && clause.Patterns.Cast<Pattern.Variable>().All(p => p.Name != updated.Name)
                && source == 2 && MatchesVariables(first.Arguments, clause.Patterns.Cast<Pattern.Variable>().ToArray())
                && clause.Patterns.Cast<Pattern.Variable>().All(p => !IsWildcard(p))
                && target.Name == updated.Name && item.Name == key.Name && original.Name == state.Name
                && TryResolveOrdinaryCallTarget(change, out _) && HasThreadedRecord(function, prior)
                && !owner.IsDeclaredNative((first.Function, 3))
                && localFunctions.TryGetValue((first.Function, 3), out var callee) && !callee.IsInlineFailure
                && callee.Clauses.All(branch => branch.Body is Expr.RecordUpdate next
                    && next.Name == replacement.Name && next.Arity == replacement.Arity))
            {
                // The field comes from the old state, while update_record must
                // use the result of the first call. Swap only after projecting.
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                var at = EmitBranchCall(first, location);
                owner.EmitTuplePart(
                    0,
                    prior.Index,
                    1,
                    YRegisterTag
                );
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                EmitRangeTrim(1, 1);
                EmitBranchCall(change, at);
                CompleteUpdate(replacement);

                return true;
            }

            Expr expression = clause.Body;
            Expr.RecordUpdate? update = null;
            Expr.Case? choice = null;
            if (expression is Expr.RecordUpdate { Value: Expr.Variable basis, Fields: [var assignment] } record)
            {
                if (basis.Name != state.Name)
                {
                    return false;
                }

                update = record;
                expression = assignment.Value;
            }
            else if (expression is Expr.Case decision)
            {
                expression = decision.Value;
                choice = decision;
            }

            if (expression is not Expr.Call
                {
                    Arguments: [.., Expr.RecordAccess { Value: Expr.Variable read } field]
                } call || read.Name != state.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || call.Arguments.Count < function.Arity || call.Arguments.Count > FirstReservedXRegister
                || update is not null && (update.Name != field.Name || update.Arity != field.Arity))
            {
                return false;
            }

            for (int index = 0; index < source; index++)
            {
                if (call.Arguments[index] is not Expr.Variable value
                    || clause.Patterns[index] is not Pattern.Variable parameter
                    || value.Name != parameter.Name || IsWildcard(parameter))
                {
                    return false;
                }
            }

            var constants = new List<(int Destination, Term Value)>();
            for (int index = source; index < call.Arguments.Count - 1; index++)
            {
                if (!TryFoldSourceConstant(call.Arguments[index], out var constant))
                {
                    return false;
                }

                constants.Add((index, constant));
            }

            if (!HasThreadedRecord(function, field))
            {
                return false;
            }

            if (choice is not null)
            {
                if (choice.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable matched] }],
                        Body: Expr.Variable returned
                    },
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom alternate }], Body: var fallback }]
                    || returned.Name != matched.Name || IsWildcard(matched)
                    || clause.Patterns.Cast<Pattern.Variable>().Any(variable => variable.Name == matched.Name)
                    || !TryFoldSourceConstant(fallback, out var other))
                {
                    return false;
                }

                int notTuple = Label();
                int failed = Label();
                EmitFrameAllocation(function.Arity, 0);
                Prepare();
                EmitBranchCall(call, location);
                EmitCheckedPairSelector(tag, notTuple, failed);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitFrameReturn();
                Mark(notTuple);
                owner.EmitAtomTest(0, alternate.Name, failed);
                owner.EmitConstant(other, 0);
                owner.EmitFrameReturn();
                Mark(failed);
                owner.Op(CaseEnd, XRegisterTag, 0);

                return true;
            }

            if (update is null)
            {
                Prepare();
                EmitPreparedTail(call, location);
            }
            else
            {
                EmitFrameAllocation(function.Arity, 1);
                SaveOutgoingX(source, 0);
                Prepare();
                EmitBranchCall(call, location);
                CompleteUpdate(update);
            }

            return true;

            void Prepare()
            {
                owner.EmitTuplePart(source, field.Index, call.Arguments.Count - 1);
                owner.EmitIndependentCallMoves(constants);
            }

            void CompleteUpdate(Expr.RecordUpdate change)
            {
                EmitOwnedRecordHeap(change.Arity + 1, 1);
                EmitOwnedRecordUpdate(
                    change.Arity,
                    YRegisterTag,
                    0,
                    0,
                    [(change.Fields[0].Index, XRegisterTag, 0, null)]
                );
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitConstructedFinalArgument(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable local, Value: var value },
                            Expr.Call { Arguments: [.., Expr.Variable bound] } consume,
                            Expr.Call { Arguments: [var last] } finish]
                    }
                } || bound.Name != local.Name || !DistinctBindings(input, local)
                || !TryResolveOrdinaryCallTarget(consume, out _) || consume.Arguments.Count > FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(finish, out _, allowControlTransfer: true)
                || !TryFoldSourceConstant(last, out var result))
            {
                return false;
            }

            var tuple = value is Expr.RecordConstruction record ? RecordExpressions.Create(record) : value as Expr.Tuple;
            if (tuple is not { Items: [var marker, Expr.Call first, _, ..] }
                || !TryFoldSourceConstant(marker, out var tag) || !MatchesVariables(first.Arguments, input)
                || !TryResolveOrdinaryCallTarget(first, out _)
                || tuple.Items.Skip(2).Any(item => item is not Expr.Call { Arguments: [] } call
                    || !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var constants = new List<Term>();
            foreach (var argument in consume.Arguments.SkipLast(1))
            {
                if (!TryFoldSourceConstant(argument, out var constant))
                {
                    return false;
                }

                constants.Add(constant);
            }

            int slots = tuple.Items.Count - 2;
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, slots);
            var current = location;
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                current = EmitBranchCall((Expr.Call)tuple.Items[index], current);
                if (index <= slots)
                {
                    SaveOutgoingX(0, slots - index);
                }
            }

            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, constants.Count);
            owner.LiteralOperand(tag);
            for (int index = slots - 1; index >= 0; index--)
            {
                owner.Operand(YRegisterTag, index);
            }
            owner.Operand(XRegisterTag, 0);
            foreach (int index in IndependentCallMoveOrder(constants.Count))
            {
                if (index == 0)
                {
                    EmitRangeTrim(slots, 0);
                }

                owner.EmitConstant(constants[index], index);
            }
            if (constants.Count == 0)
            {
                EmitRangeTrim(slots, 0);
            }

            current = EmitBranchCall(consume, current);
            owner.EmitConstant(result, 0);
            EmitBranchTail(finish, 0, current);

            return true;
        }

        private bool TryEmitRetainedChoiceCalls(FunctionDefinition function, Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable key, _, _, .., Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call probe, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: var clear }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call query, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Literal { Value: var empty }],
                                    Body: Expr.Call { Module: null, DynamicRemote: false } wait
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable found],
                                    Body: Expr.Tuple { Items: [var present, Expr.Variable item, Expr.Call consume] }
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable stopped],
                            Body: Expr.Tuple { Items: [var rejected, Expr.Variable cause, Expr.Call read, Expr.Call remove] }
                        }]
                    }
                } || found.Name != item.Name || stopped.Name != cause.Name || IsWildcard(found) || IsWildcard(stopped)
                || clause.Patterns.Cast<Pattern.Variable>().Any(parameter => IsWildcard(parameter)
                    || parameter.Name == found.Name || parameter.Name == stopped.Name)
                || !MatchesVariables(wait.Arguments, clause.Patterns.Cast<Pattern.Variable>().ToArray())
                || !entries.TryGetValue((wait.Function, function.Arity), out int entry)
                || !TryFoldSourceConstant(present, out var firstTag) || !TryFoldSourceConstant(rejected, out var secondTag)
                || new[] { probe, query, consume, read, remove }.Any(call => !MatchesVariables(call.Arguments, key, state)
                    || !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int arity = function.Arity;
            int foundCase = Label();
            int otherCase = Label();
            EmitBranchFrame(arity, 1);
            owner.MoveRegister(
                XRegisterTag,
                arity - 1,
                XRegisterTag,
                1
            );
            var current = EmitBranchCall(probe, location);
            Test(clear, otherCase);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(0, 1);
            ReloadOutgoingY(arity, 0);
            var previous = EmitBranchCall(query, current);
            Test(empty, foundCase);
            for (int index = arity - 1; index >= 0; index--)
            {
                ReloadOutgoingY(arity - index, index);
            }
            EmitTailLocal(owner.LocalCallTarget(wait.Function, arity, entry), arity, arity + 1);

            Mark(foundCase);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(arity, 0);
            Keep(0, arity);
            EmitRangeTrim(arity, 1);
            EmitBranchCall(consume, previous);
            Finish(firstTag, 1);

            // Both calls consume key and state. Preserve the first result
            // across the second, moving it into the expired key slot.
            Mark(otherCase);
            ReloadOutgoingY(1, 1);
            Keep(0, arity - 1);
            Keep(1, arity - 2);
            EmitRangeTrim(arity - 2, 3);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(read, current);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 2);
            EmitBranchCall(remove, previous);
            Finish(secondTag, 2);

            return true;

            void Test(Term expected, int other)
            {
                SaveOutgoingX(0, 0);
                owner.Op(ExactEqualTest, LabelTag, other);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected);
            }

            void Keep(int from, int to) => owner.MoveRegister(
                YRegisterTag,
                from,
                YRegisterTag,
                to
            );

            void Finish(Term tag, int slots)
            {
                EmitOwnedRecordHeap(slots + 3, 1);
                owner.EmitTupleHeader(XRegisterTag, slots + 2);
                owner.LiteralOperand(tag);
                for (int index = 0; index < slots; index++)
                {
                    owner.Operand(YRegisterTag, index);
                }
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }

        private bool TryEmitMessageRecordPaths(FunctionDefinition function, int functionInfo)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                0 => TryEmitBoundEnvelope(function),
                1 => TryEmitSavedRecipient(function) || TryEmitCheckedSetup(function, functionInfo),
                2 => TryEmitBoundEnvelope(function) || TryEmitSavedRecipient(function)
                    || TryEmitCompleteRecordReplacement(function) || TryEmitDiscardedFieldEffect(function),
                3 => TryEmitRecordReplySelection(function, functionInfo),
                _ => false
            };
        }

        // Evaluate the nullary BIF before any non-constant part of the payload.
        // A nested append extends its lifetime across a call, but only the
        // recipient survives send itself.
        private bool TryEmitSavedRecipient(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable recipient, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable destination,
                            Right: Expr.Tuple
                            {
                                Items: [Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, var payload]
                            }
                        } send,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable retained, var seed]
                        } next]
                    }
                }] || recipient.Name != destination.Name || recipient.Name != retained.Name || IsWildcard(recipient)
                || !owner.ResolvesErlangBif(self) || !entries.TryGetValue((next.Function, 2), out int entry)
                || !TryFoldSourceConstant(seed, out var initial))
            {
                return false;
            }

            var current = location;
            if (function.Arity == 1 && TryFoldSourceConstant(payload, out var literal))
            {
                EmitFrameAllocation(1, 1, 3);
                SaveOutgoingX(0, 0);
                EmitReceiverSelf(0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(literal);
            }
            else if (function.Clauses[0].Patterns is [_, Pattern.Variable input]
                && DistinctBindings(recipient, input)
                && payload is Expr.Tuple
                {
                    Items: [var tag, Expr.List
                    {
                        Items: [var head],
                        Tail: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable list } append
                    }]
                }
                && input.Name == list.Name && TryFoldSourceConstant(append.Right, out var suffix)
                && TryFoldSourceConstant(tag, out var marker) && TryFoldSourceConstant(head, out var prefix))
            {
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(0, 1);
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, self.Function, 0));
                owner.Operand(YRegisterTag, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(suffix, 1);
                owner.EmitArithmeticLine(append.SourceLine, ref current);
                EmitAppend();
                EmitOwnedRecordHeap(ConsHeapWords + 2 * 3, 1);
                EmitBranchCons(() => owner.LiteralOperand(prefix), 0, 0);
                EmitPayloadPair(marker);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitRangeTrim(1, 1);
            }
            else
            {
                return false;
            }

            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(send.SourceLine, ref current);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(initial, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(next.Function, 2, entry), 2, 1);

            return true;
        }

        private void EmitPayloadPair(Term tag)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
        }

        private bool TryEmitBoundEnvelope(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            var bindings = new Dictionary<string, int>(StringComparer.Ordinal);
            Expr.Receive receive;
            Expr.Call? producer = null;
            Term[] constants = [];
            if (clause is { Patterns: [Pattern.Variable peer, Pattern.Variable acc], Body: Expr.Receive loop }
                && DistinctBindings(peer, acc))
            {
                bindings.Add(peer.Name, 1);
                bindings.Add(acc.Name, 0);
                receive = loop;
            }
            else if (clause is
            {
                Patterns: [], Body: Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call setup }, Expr.Receive once]
                }
            }
                && !IsWildcard(result) && TryResolveOrdinaryCallTarget(setup, out _)
                && setup.Arguments.Count <= FirstReservedXRegister)
            {
                constants = new Term[setup.Arguments.Count];
                for (int index = 0; index < constants.Length; index++)
                {
                    if (!TryFoldSourceConstant(setup.Arguments[index], out constants[index]))
                    {
                        return false;
                    }
                }

                producer = setup;
                bindings.Add(result.Name, 0);
                receive = once;
            }
            else
            {
                return false;
            }

            if (receive is not
                {
                    Timeout: Expr.Literal { Value: Integer timeout }, After: { } expired,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Variable sender, Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom tag }, var marker]
                            }]
                        }],
                        Body: var complete
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Variable from, Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom alternate }, Pattern.Variable value]
                            }]
                        }],
                        Body: var process
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom eventTag }, Pattern.Variable source, Pattern.Variable reason]
                        }],
                        Body: var notify
                    }]
                }
                || timeout.Value <= 0 || timeout.Value > uint.MaxValue
                || !bindings.TryGetValue(sender.Name, out int peerSlot) || from.Name != sender.Name || source.Name != sender.Name
                || !tag.Equals(alternate) || IsWildcard(value) || IsWildcard(reason)
                || bindings.ContainsKey(value.Name) || bindings.ContainsKey(reason.Name)
                || ClosedMessageMarker(marker) is not { } expected
                || PlanMessageReturn(complete, null, bindings) is not { } done
                || PlanMessageReturn(process, value.Name, bindings) is not { } item
                || PlanMessageReturn(notify, reason.Name, bindings) is not { } signal
                || PlanMessageReturn(expired, null, bindings) is not { } after)
            {
                return false;
            }

            EmitFrameAllocation(function.Arity, bindings.Count);
            if (producer is null)
            {
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
            }
            else
            {
                EmitFrameInitialization(0, 1);
                owner.EmitIndependentCallMoves(constants.Select((value, index) => (index, value)).ToList());

                EmitBranchCall(producer, location);
                SaveOutgoingX(0, 0);
            }

            int scan = Label();
            int eventCase = Label();
            int dataCase = Label();
            int other = Label();
            int skip = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, dataCase), (3, eventCase)]);
            Mark(eventCase);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, eventTag.Name, skip);
            EmitReceiveCompare(
                2,
                peerSlot,
                skip,
                false
            );
            CommitMessage(signal, 2);

            Mark(dataCase);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                skip
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected);
            EmitReceiveCompare(
                1,
                peerSlot,
                skip,
                false
            );
            CommitMessage(done, null);
            Mark(other);
            EmitReceiveCompare(
                1,
                peerSlot,
                skip,
                false
            );
            CommitMessage(item, null);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.LiteralOperand(timeout);
            owner.instructions.WriteByte(ReceiveTimeout);
            after.Emit();

            return true;

            // Only a matched message may be removed. Before this point the
            // mailbox term stays live in X0 across the heap reservation.
            void CommitMessage(MessageReturnPlan plan, int? field)
            {
                if (plan.HeapWords != 0)
                {
                    EmitOwnedRecordHeap(plan.HeapWords, 1);
                }
                if (field is int index)
                {
                    owner.EmitTuplePart(0, index, 0);
                }

                owner.instructions.WriteByte(RemoveMessage);
                plan.Emit();
            }
        }

        private static Term? ClosedMessageMarker(Pattern pattern)
        {
            if (pattern is not Pattern.List { Tail: null } list)
            {
                return ReadClosedTuplePatternLiteral(pattern);
            }

            Term result = Nil.Value;
            for (int index = list.Items.Count - 1; index >= 0; index--)
            {
                if (ReadClosedTuplePatternLiteral(list.Items[index]) is not { } item)
                {
                    return null;
                }

                result = new Cons(item, result);
            }

            return result;
        }

        private sealed record MessageReturnPlan(int HeapWords, Action Emit);

        private MessageReturnPlan? PlanMessageReturn(
            Expr expression, string? incoming, IReadOnlyDictionary<string, int> bindings
        )
        {
            int frame = bindings.Count;
            if (expression is Expr.Variable result && bindings.TryGetValue(result.Name, out int saved))
            {
                return new(0, () =>
                {
                    ReloadOutgoingY(saved, 0);
                    owner.EmitFrameReturn(frame);
                });
            }

            if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _, allowControlTransfer: true))
            {
                return null;
            }

            if (call.Arguments is [Expr.Variable variable] && bindings.TryGetValue(variable.Name, out int input))
            {
                return new(0, () =>
                {
                    ReloadOutgoingY(input, 0);
                    EmitBranchTail(call, frame, location);
                });
            }

            if (call.Arguments is [var constant] && TryFoldSourceConstant(constant, out var literal))
            {
                return new(0, () =>
                {
                    owner.EmitConstant(literal, 0);
                    EmitBranchTail(call, frame, location);
                });
            }

            if (incoming is null)
            {
                return null;
            }

            if (call.Arguments is [Expr.Tuple { Items: [var key, Expr.Variable value] }]
                && value.Name == incoming && TryFoldSourceConstant(key, out var tag))
            {
                return new(3, () =>
                {
                    EmitPayloadPair(tag);
                    EmitBranchTail(call, frame, location);
                });
            }

            if (call.Module is null && call.Arguments is [
                    Expr.Variable first, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }]
                && item.Name == incoming && bindings.TryGetValue(first.Name, out int peer)
                && bindings.TryGetValue(tail.Name, out int previous)
                && entries.TryGetValue((call.Function, 2), out int entry))
            {
                return new(
                    ConsHeapWords,
                    () =>
                {
                    owner.Op(PutList, XRegisterTag, 0);
                    owner.Operand(YRegisterTag, previous);
                    owner.Operand(XRegisterTag, 1);
                    ReloadOutgoingY(peer, 0);
                    EmitTailLocal(owner.LocalCallTarget(call.Function, 2, entry), 2, frame);
                }
                );
            }

            return null;
        }

        private bool TryEmitCheckedSetup(FunctionDefinition function, int functionInfo)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil], Body: Expr.Sequence
                    {
                        Items: [_, ..,
                        Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Call probe, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple
                                    {
                                        Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable unused]
                                    }],
                                    Body: Expr.Call { Arguments: [] } success
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable original],
                                    Body: Expr.Call
                                    {
                                        Function: AutoImportNames.Exit,
                                        Arguments: [Expr.Tuple { Items: [var reason, Expr.Variable failed] }]
                                    } reject
                                }]
                            }
                        },
                        Expr.Tuple { Items: [var wrapper, var construction] }]
                    } sequence
                } clause]
                || !IsEmptyListPattern(nil) || !DistinctBindings(original, result)
                || !IsWildcard(unused) && (unused.Name == result.Name || unused.Name == original.Name)
                || original.Name != failed.Name || !owner.ResolvesErlangBif(reject)
                || !TryResolveOrdinaryCallTarget(success, out _) || !TryFoldSourceConstant(reason, out var error)
                || !TryFoldSourceConstant(wrapper, out var outer))
            {
                return false;
            }

            var tuple = construction is Expr.RecordConstruction record ? RecordExpressions.Create(record) : construction as Expr.Tuple;
            if (tuple is not { Items: [var key, Expr.Variable returned] } || returned.Name != result.Name
                || !TryFoldSourceConstant(key, out var inner))
            {
                return false;
            }

            // Reuse the constant-call planner, but do not erase an earlier
            // binding of a variable that is tested by the case expression.
            var leading = sequence.Items.SkipLast(2).ToArray();
            if (leading.Any(item => item is not Expr.Call)
                || ReadConstantCallSequence(clause with { Body = new Expr.Sequence([.. leading, probe]) }) is not { } prefix
                || prefix.Calls.Any(step => !TryResolveOrdinaryCallTarget(step.Source, out _)
                    && !(IsConstantSequenceBif(step.Source) && owner.ResolvesErlangBif(step.Source))))
            {
                return false;
            }

            int unsupported = Label();
            owner.EmitNilTest(XRegisterTag, 0, functionInfo);
            EmitFrameAllocation(0, 0);
            var current = location;
            foreach (var step in prefix.Calls)
            {
                owner.EmitIndependentCallMoves(step.Arguments);
                current = EmitBranchCall(step.Source, current);
            }

            EmitDetailRecordTest(
                0,
                2,
                tag,
                unsupported
            );
            EmitBranchCall(success, current);
            EmitOwnedRecordHeap(2 * 3, 1);
            EmitPayloadPair(inner);
            EmitPayloadPair(outer);
            owner.EmitFrameReturn();
            // exit/1 has no normal return. Its path never reaches the result
            // constructor, and keeps the original selector in X0.
            Mark(unsupported);
            EmitOwnedRecordHeap(3, 1);
            EmitPayloadPair(error);
            EmitBranchTail(reject, 0, current);

            return true;
        }

        private bool TryEmitDiscardedFieldEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable ignored, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.RecordAccess { Value: Expr.Variable source, SourceLine: > 0 } access,
                            Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal { Value: var sentinel }], Body: var discarded },
                            {
                                Guard: null, Patterns: [Pattern.Variable input],
                                Body: Expr.Call { Arguments: [Expr.Variable argument] } effect
                            }]
                        }, var result]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(input, state)
                || ignored.Name == input.Name || source.Name != state.Name || argument.Name != input.Name
                || !TryFoldSourceConstant(discarded, out _) || !TryFoldSourceConstant(result, out var done)
                || !TryResolveOrdinaryCallTarget(effect, out _)
                    && !(effect.Function == AutoImportNames.PortClose && owner.ResolvesErlangBif(effect)))
            {
                return false;
            }

            int finish = Label();
            int invalid = Label();
            EmitDetailRecordTest(
                1,
                access.Arity,
                Term.A(access.Name),
                invalid
            );
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, access.Index, 0);
            owner.Op(ExactNotEqualTest, LabelTag, finish);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel);
            EmitBranchCall(effect, location);
            Mark(finish);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn();
            Mark(invalid);
            owner.EmitLine(new(access.PreprocessorFile, access.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }

        private bool TryEmitCompleteRecordReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } input,
                        Pattern.Variable state],
                    Body: Expr.Tuple
                    {
                        Items: [
                            var header, Expr.Tuple { Items: [var key, Expr.Variable payload] },
                            Expr.RecordUpdate { Value: Expr.Variable source, FailureSourceLine: > 0 } update]
                    }
                } clause,
                {
                    Guard: null, Patterns: [_, Pattern.Variable other],
                    Body: Expr.Tuple { Items: [var fallback, Expr.Variable retained] }
                } otherwise]
                || state.Name != source.Name || other.Name != retained.Name
                || !HasUnconditionalParameters(otherwise) || IsWildcard(other)
                || !HasUnconditionalParameters(clause with { Patterns = [.. input.Items.Skip(1), state] })
                || IsWildcard(state) || payload.Name == state.Name || payload.Name == VariableScopeNames.Wildcard
                || !TryFoldSourceConstant(header, out var outer) || !TryFoldSourceConstant(key, out var inner)
                || !TryFoldSourceConstant(fallback, out var defaultTag)
                || update.Fields.Count != update.Arity - 1)
            {
                return false;
            }

            int field = input.Items.ToList().FindIndex(item => item is Pattern.Variable v && v.Name == payload.Name);
            if (field < 1)
            {
                return false;
            }

            // A complete overwrite still has to check the old record. Only
            // after all fields are proved constant may the new value be folded.
            var fields = new Term[update.Arity];
            fields[0] = Term.A(update.Name);
            foreach (var assignment in update.Fields)
            {
                if (assignment.Index < 1 || assignment.Index >= fields.Length || fields[assignment.Index] is not null
                    || !TryFoldSourceConstant(assignment.Value, out fields[assignment.Index]))
                {
                    return false;
                }
            }

            int different = Label();
            int invalid = Label();
            EmitDetailRecordTest(
                0,
                input.Items.Count,
                tag,
                different
            );
            EmitDetailRecordTest(
                1,
                update.Arity,
                Term.A(update.Name),
                invalid
            );
            EmitOwnedRecordHeap(3 + 4, 1);
            owner.EmitTuplePart(0, field, 0);
            EmitPayloadPair(inner);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(outer);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.Tuple(fields));
            owner.instructions.WriteByte(Return);

            Mark(different);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(defaultTag);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitLine(new(update.FailureSourceFile, update.FailureSourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }

        private sealed record RecordReplyArm(
            Atom Selector,
            Expr.RecordAccess Access,
            Expr.Call Call,
            Term Tag
        );

        private bool TryEmitRecordReplySelection(FunctionDefinition function, int functionInfo)
        {
            // Tuple and atom constructors are disjoint. The tuple shape is
            // checked before any record access, preserving function_clause
            // with all original arguments if this is an unknown request.
            RecordReplyArm? tagged = null;
            var atoms = new SortedDictionary<Atom, RecordReplyArm>(AtomDispatchOrder);
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [var request, Pattern.Variable ignored, Pattern.Variable state],
                        Body: Expr.Tuple
                        {
                            Items: [
                                var header, Expr.Call
                            {
                                Arguments: [Expr.RecordAccess { Value: Expr.Variable source, SourceLine: > 0 } field, ..]
                            } call,
                                Expr.Variable retained]
                        }
                    }
                    || state.Name == ignored.Name || IsWildcard(state)
                    || state.Name != source.Name || state.Name != retained.Name
                    || !TryFoldSourceConstant(header, out var reply) || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                if (request is Pattern.Literal { Value: Atom selector } && call.Arguments.Count == 1
                    && atoms.TryAdd(selector, new(
                        selector,
                        field,
                        call,
                        reply
                    )))
                {
                    continue;
                }

                if (tagged is not null || request is not Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable argument]
                    }
                    || !DistinctBindings(state, argument) || ignored.Name == argument.Name
                    || call.Arguments is not [_, Expr.Variable supplied] || supplied.Name != argument.Name)
                {
                    return false;
                }

                tagged = new(
                    key,
                    field,
                    call,
                    reply
                );
            }

            if (tagged is null || atoms.Count < 2)
            {
                return false;
            }

            int atomCase = Label();
            var arms = atoms.Reverse().Select(item => (Arm: item.Value, Label: Label())).ToArray();
            var errors = arms.Select(pair => pair.Arm).Prepend(tagged)
                .Select(arm => At(arm.Access)).Distinct().ToDictionary(at => at, _ => Label());
            owner.Op(IsTuple, LabelTag, atomCase);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tagged.Selector,
                functionInfo,
                TupleTypeBits
            );
            EmitArm(tagged);
            Mark(atomCase);
            owner.EmitMembershipSelect(
                0,
                functionInfo,
                arms.Reverse().Select(pair => ((Term)pair.Arm.Selector, pair.Label))
            );
            foreach (var arm in arms)
            {
                Mark(arm.Label);
                EmitArm(arm.Arm);
            }

            foreach (var (at, label) in errors)
            {
                Mark(label);
                owner.EmitLine(at);
                owner.Op(BadRecord, XRegisterTag, 2);
            }

            return true;

            static BeamSourceLocation At(Expr.RecordAccess access) => new(access.PreprocessorFile, access.SourceLine);

            void EmitArm(RecordReplyArm arm)
            {
                EmitDetailRecordTest(
                    2,
                    arm.Access.Arity,
                    Term.A(arm.Access.Name),
                    errors[At(arm.Access)]
                );
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                if (arm.Call.Arguments.Count == 2)
                {
                    owner.EmitTuplePart(2, arm.Access.Index, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.EmitTuplePart(2, arm.Access.Index, 0);
                }

                EmitBranchCall(arm.Call, location);
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(arm.Tag);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitEnvelopePaths(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            // Anonymous functions are passed as recursiveClosure even if no self binding exists.
            if (recursiveClosure is not null)
            {
                return recursiveClosure is { SelfName: null, CaptureCount: 0, GuardFailure: null }
                    && TryEmitEmptyOrMemberFold(function);
            }

            return TryEmitProtectedTupleSend(function) || TryEmitEnvelopeLoop(function);
        }

        private bool TryEmitProtectedTupleSend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var ignoredNode, var empty, var ignoredValue], Body: Expr.Literal emptyResult },
                {
                    Guard: null, Patterns: [Pattern.Variable node, Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable message,
                            Value: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable a, Expr.Variable b] }
                        },
                            Expr.Try
                        {
                            Clauses: [], After: null,
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Send,
                                Left: Expr.Tuple { Items: [Expr.Literal { Value: Atom registered }, Expr.Variable target] },
                                Right: Expr.Tuple
                                {
                                    Items: [
                                            Expr.Call
                                    {
                                        Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Self,
                                        DynamicRemote: false, Arguments: []
                                    } self,
                                            Expr.Variable payload]
                                }
                            } send,
                            Catches: [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom { Name: ErlangExceptionClasses.Error } }, var reason, var stack]
                                }],
                                Body: Expr.Literal recovery
                            }]
                        }]
                    }
                }]
                || !IsWildcard(ignoredNode) || !IsEmptyListPattern(empty) || !IsWildcard(ignoredValue)
                || !DistinctBindings(
                    node,
                    first,
                    second,
                    message
                ) || !IsWildcard(reason) || !IsWildcard(stack)
                || a.Name != first.Name || b.Name != second.Name || target.Name != node.Name || payload.Name != message.Name
                || !owner.ResolvesErlangBif(self))
            {
                return false;
            }

            int nonempty = Label();
            int handler = Label();
            int rethrow = Label();
            owner.Op(IsNil, LabelTag, nonempty);
            owner.Operand(XRegisterTag, 1);
            owner.EmitLiteralReturn(emptyResult.Value);
            Mark(nonempty);

            // Build the payload outside the protected region. No argument survives the exceptional edge.
            EmitFrameAllocation(function.Arity, 1, 4);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitOwnedRecordHeap(6, 2);
            EmitNullaryValue(self, 2);
            EmitMessagePair(
                registered,
                XRegisterTag,
                0,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitMessageSource(send, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                ErlangExceptionClasses.Error,
                rethrow,
                AtomTypeBits
            );
            owner.EmitConstant(recovery.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private bool TryEmitEmptyOrMemberFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable item, Pattern.Variable accumulator],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable key] } lookup,
                        Clauses: [
                        { Guard: null, Patterns: [var empty], Body: var initial },
                        {
                            Guard: null, Patterns: [Pattern.Variable candidates],
                            Body: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                                    Arguments: [
                                            Expr.Call
                                    {
                                        Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Node,
                                        Arguments: [], DynamicRemote: false
                                    } local,
                                            Expr.Variable list]
                                } membership
                            } decision
                        }]
                    }
                }]
                || !DistinctBindings(item, accumulator, candidates) || key.Name != item.Name || !IsEmptyListPattern(empty)
                || list.Name != candidates.Name || !TryResolveOrdinaryCallTarget(lookup, out _) || !owner.ResolvesErlangBif(local)
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || !IsCons(initial, item, accumulator) || !IsCons(yes, item, accumulator)
                || no is not Expr.Variable same || same.Name != accumulator.Name)
            {
                return false;
            }

            // Only lists:member/2 proves boolean on every normal return. Share the two identical cons exits.
            int include = Label();
            int skip = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(lookup, location);
            owner.Op(ExactNotEqualTest, LabelTag, include);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitNullaryValue(local, 0);
            EmitBranchCall(membership, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, skip);
            Mark(include);
            EmitOwnedRecordHeap(2, 0);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(skip);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(2);

            return true;

            static bool IsCons(Expr expression, Pattern.Variable head, Pattern.Variable tail) =>
                expression is Expr.List { Items: [Expr.Variable h], Tail: Expr.Variable t }
                && h.Name == head.Name && t.Name == tail.Name;
        }

        private bool TryEmitEnvelopeLoop(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable state],
                    Body: Expr.Receive
                    {
                        Timeout: null, After: null,
                        Clauses: [
                            ..,
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom control }, Pattern.Variable sender, Pattern.Variable request]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Call
                                {
                                    Arguments: [
                                                Expr.Literal format, Expr.List
                                    {
                                        Tail: null, Items: [Expr.Literal prefix, Expr.Variable from, Expr.Variable msg]
                                    }]
                                } trace,
                                        Expr.Match
                                {
                                    Pattern: Pattern.Variable value,
                                    Value: Expr.RecordAccess { Value: Expr.Variable subject } access
                                },
                                        Expr.Call
                                {
                                    Arguments: [
                                                Expr.Variable original, Expr.Variable peer, Expr.Variable projected,
                                                Expr.Literal identity, var initial, Expr.Variable retained]
                                } dispatch]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable unmatched],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Call
                                {
                                    Arguments: [
                                                Expr.Literal otherFormat,
                                                Expr.List { Tail: null, Items: [Expr.Literal otherPrefix, Expr.Variable other] }]
                                } report,
                                        Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable same] } recur]
                            }
                        }]
                    } receive
                }]
                || !DistinctBindings(
                    state,
                    sender,
                    request,
                    value
                ) || !DistinctBindings(state, unmatched)
                || from.Name != sender.Name || msg.Name != request.Name || subject.Name != state.Name
                || original.Name != request.Name || peer.Name != sender.Name || projected.Name != value.Name
                || retained.Name != state.Name || other.Name != unmatched.Name || same.Name != state.Name
                || access.Index <= 0 || access.Index >= access.Arity
                || recur.Function != function.Name || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !AttributeLiteral.TryNormalizeConstant(initial, out Term seed)
                || !TryResolveOrdinaryCallTarget(trace, out _) || !TryResolveOrdinaryCallTarget(dispatch, out _)
                || !TryResolveOrdinaryCallTarget(report, out _) || receive.Clauses.Count < 4)
            {
                return false;
            }

            var actions = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            bool closure = false;
            int target = owner.LocalCallTarget(function.Name, function.Arity, entry);
            foreach (Clause arm in receive.Clauses.SkipLast(2))
            {
                if (ReadEnvelopeAction(
                    arm,
                    state,
                    recur.Function,
                    target
                ) is not { } plan
                    || !actions.TryAdd(plan.Tag, plan.Emit) || plan.Closure && closure)
                {
                    return false;
                }

                closure |= plan.Closure;
            }

            if (!closure)
            {
                return false;
            }

            const int frame = 3;
            const int stateSlot = frame - 1;
            int loop = Label();
            int longTuple = Label();
            int shortTuple = Label();
            var blocks = actions.Reverse().Select(pair => (Key: pair.Key, Target: Label(), Emit: pair.Value)).ToArray();
            int fallback = Label();
            int wait = Label();
            int badRecord = Label();
            EmitBranchFrame(1, frame - 1);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                shortTuple,
                3,
                longTuple,
                fallback
            );

            // The catch-all consumes the original message, so every failed discriminator must preserve X0.
            Mark(longTuple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, control.Name, fallback);
            EmitOwnedRecordHeap(6, 1);
            for (int field = 1; field <= 2; field++)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, stateSlot - field);
            }

            owner.instructions.WriteByte(RemoveMessage);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.LiteralOperand(prefix.Value), 0, 1);
            owner.EmitConstant(format.Value, 0);
            var at = EmitBranchCall(trace, location);

            // Neither a public continuation nor a remote sender establishes the record type.
            owner.EmitRecordTest(
                badRecord,
                YRegisterTag,
                stateSlot,
                Term.A(access.Name),
                access.Arity
            );
            EmitSavedTuplePart(
                stateSlot,
                access.Index,
                XRegisterTag,
                2
            );
            owner.EmitConstant(identity.Value, 3);
            owner.EmitConstant(seed, 4);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(stateSlot, 5);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(dispatch, frame, at);

            Mark(shortTuple);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                3,
                fallback
            );
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 3);
            owner.EmitTuplePart(1, 2, 1);
            EmitAtomMatrixSelection(2, fallback, blocks.Reverse().Select(block => (block.Key, block.Target)));
            foreach (var block in blocks)
            {
                Mark(block.Target);
                block.Emit();
            }

            Mark(fallback);
            EmitOwnedRecordHeap(4, 1);
            owner.instructions.WriteByte(RemoveMessage);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.LiteralOperand(otherPrefix.Value), 0, 1);
            owner.EmitConstant(otherFormat.Value, 0);
            EmitBranchCall(report, location);
            ReloadOutgoingY(stateSlot, 0);
            EmitTailLocal(target, function.Arity, frame);
            Mark(wait);
            owner.Op(Wait, LabelTag, loop);
            Mark(badRecord);
            owner.EmitArithmeticLine(access.SourceLine, ref at);
            owner.Op(BadRecord, YRegisterTag, stateSlot);

            return true;
        }

        private (Atom Tag, bool Closure, Action Emit)? ReadEnvelopeAction(
            Clause clause,
            Pattern.Variable state,
            string function,
            int entry
        )
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                            Pattern.Variable ignored,
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable first, Pattern.Variable second] }]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            ..,
                            Expr.Call { Arguments: [Expr.Variable data, Expr.Variable context] } apply,
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable saved] } recur]
                    } sequence
                }
                || !DistinctBindings(state, first, second) || !IsWildcard(ignored) && !DistinctBindings(
                    state,
                    first,
                    second,
                    ignored
                )
                || context.Name != second.Name || saved.Name != state.Name || recur.Function != function
                || !TryResolveOrdinaryCallTarget(apply, out _))
            {
                return null;
            }

            const int frame = 3;
            if (sequence.Items.Count == 2 && data.Name == first.Name)
            {
                return (tag, false, () =>
                {
                    owner.MoveToX0(XRegisterTag, 3);
                    owner.instructions.WriteByte(RemoveMessage);
                    EmitBranchCall(apply, location);
                    ReloadOutgoingY(frame - 1, 0);
                    EmitTailLocal(entry, 1, frame);
                }
                );
            }

            if (sequence.Items is not [
                Expr.Match { Pattern: Pattern.Variable callback, Value: Expr.Fun { SelfName: null } transform },
                Expr.Match
                {
                    Pattern: Pattern.Variable result,
                    Value: Expr.Call { Arguments: [Expr.Variable invoked, var initial, Expr.Variable source] } fold
                },
                _, _]
                || !DistinctBindings(
                    state,
                    first,
                    second,
                    callback,
                    result
                )
                || ignored.Name == callback.Name || ignored.Name == result.Name
                || invoked.Name != callback.Name || source.Name != first.Name || data.Name != result.Name
                || !TryResolveOrdinaryCallTarget(fold, out _) || !AttributeLiteral.TryNormalizeConstant(initial, out Term seed))
            {
                return null;
            }

            var bindings = new[] { state, first, second, ignored }.Where(variable => !IsWildcard(variable))
                .ToDictionary(variable => variable.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (ClosureCaptures.Capture(transform, bindings).Count != 0)
            {
                return null;
            }

            return (tag, true, () =>
            {
                owner.EmitClosureAllocation(0, 4, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    2
                );
                SaveOutgoingX(1, 1);
                owner.instructions.WriteByte(RemoveMessage);
                EmitGeneralClosure(transform, heapChecked: true);
                owner.EmitConstant(seed, 1);
                var at = EmitBranchCall(fold, location);
                ReloadOutgoingY(1, 1);
                EmitRangeTrim(frame - 1, 1);
                EmitBranchCall(apply, at);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(entry, 1, 1);
            }
            );
        }

        private const int DispatchScratch = 0;
        private const int DispatchMonitor = 1;
        private const int DispatchPeer = 2;
        private const int DispatchFrame = 3;

        private sealed record MonitorForward(
            EntryCall Producer,
            EntryCall Monitor,
            Expr.Call Tail
        );

        private sealed record CorrelatedBranch(
            Atom Key,
            int PayloadWidth,
            int ExtraLabels,
            bool ConsumesMonitor,
            Action<int[]> Emit
        );

        private sealed record CorrelatedDispatch(
            int ExitWidth,
            Atom ExitTag,
            Atom ResultTag,
            Atom Envelope,
            CorrelatedBranch[] Branches
        );

        private bool TryEmitCorrelatedDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !owner.ReceiveOptimizationEnabled || !CanUseEntryTypeFacts()
                || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (ReadMonitorForward(function) is { } forward
                && localFunctions.TryGetValue((forward.Tail.Function, 2), out var target)
                && ReadCorrelatedDispatch(target) is not null)
            {
                // beam_ssa_recv:pu_is_ref_used counts demonitor/2 as a use.
                // It consumes the marker internally, so the mixed receive must
                // continue scanning from the original mailbox position.
                const int value = 0;
                const int marker = 1;
                const int frame = 2;
                EmitGeneralFrame(EntryCallLiveCount(forward.Producer, ReadNames(function.Clauses[0])), slots: frame);
                EmitEntryCall(forward.Producer);
                owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    value
                );
                EmitEntryCall(forward.Monitor, CallLocation(forward.Producer.Call, location));
                owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
                owner.Operand(XRegisterTag, 0);
                owner.EmitOrderedTailMoves([(1, 0)], [], [(0, value)]);
                EmitPreparedFrameTail(
                    new EntryCall(
                        forward.Tail,
                        null,
                        [],
                        []
                    ),
                    location,
                    frame
                );

                return true;
            }

            if (function.Clauses is not [{ Body: Expr.Receive }] || ReadCorrelatedDispatch(function) is not { } dispatch)
            {
                return false;
            }

            EmitCorrelatedDispatch(dispatch);

            return true;
        }

        private static string[] ReadNames(Clause clause) =>
            clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();

        private MonitorForward? ReadMonitorForward(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call producer },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable reference,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Monitor,
                                Arguments: [Expr.Literal { Value: Atom }, Expr.Variable monitored]
                            } monitor
                        },
                            Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable peer, Expr.Variable token]
                        } tail
                        ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause) || !DistinctBindings(result, reference)
                || monitored.Name != result.Name || peer.Name != result.Name || token.Name != reference.Name
                || !owner.ResolvesErlangBif(monitor) || !entries.ContainsKey((tail.Function, 2)))
            {
                return null;
            }

            string[] names = ReadNames(clause);
            if (names.Contains(result.Name) || names.Contains(reference.Name)
                || ReadEntryCall(producer, names) is not { } first
                || ReadEntryCall(monitor, [monitored.Name]) is not { Module: ErlangModuleNames.Module } reserve)
            {
                return null;
            }

            return new MonitorForward(first, reserve, tail);
        }

        private CorrelatedDispatch? ReadCorrelatedDispatch(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (function.Arity != 2 || owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                || function.Clauses is not
                [
                    {
                        Guard: null,
                        Patterns: [Pattern.Variable peer, Pattern.Variable reference],
                        Body: Expr.Receive { Timeout: null, After: null, Clauses: var arms }
                    }
                ]
                || !DistinctBindings(peer, reference))
            {
                return null;
            }

            int width = 0;
            Atom? exit = null;
            Atom? result = null;
            Atom? envelope = null;
            var branches = new Dictionary<Atom, CorrelatedBranch>();
            var callers = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (Clause arm in arms)
            {
                if (arm is not { Guard: null, Patterns: [Pattern.Tuple tuple] } || !HasTupleTag(tuple, out Atom tag))
                {
                    return null;
                }

                if (tuple.Items.Count > 3 && exit is null
                    && tuple.Items[1] is Pattern.Variable bound && bound.Name == reference.Name
                    && tuple.Items.Skip(2).SkipLast(1).All(item => item is Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    && tuple.Items[^1] is Pattern.Variable last && DistinctBindings(peer, reference, last)
                    && arm.Body is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable returned] }
                    && returned.Name == last.Name)
                {
                    width = tuple.Items.Count;
                    exit = tag;
                    result = wrapper;
                    continue;
                }

                if (tuple.Items is not
                    [
                        _, Pattern.Variable sender,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, var payload] }
                    ]
                    || sender.Name != peer.Name || envelope is not null && !envelope.Equals(tag)
                    || arm.Body is not Expr.Sequence sequence
                    || ReadCorrelatedBranch(
                        key,
                        payload,
                        sequence,
                        peer,
                        reference,
                        function.Name,
                        callers
                    ) is not { } branch || !branches.TryAdd(key, branch))
                {
                    return null;
                }

                envelope = tag;
            }

            if (exit is null || result is null || envelope is null || branches.Count < 2
                || !branches.Values.Any(branch => branch.ConsumesMonitor))
            {
                return null;
            }

            // The typed reference comparison is valid only when every entry
            // either creates the monitor or forwards the unchanged reference.
            bool initialized = false;
            foreach (FunctionDefinition caller in localFunctions.Values)
            {
                foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(caller.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk))
                {
                    if (expression is Expr.FunctionReference address && (address.Name, address.Arity) == signature)
                    {
                        return null;
                    }

                    if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                        || (call.Function, call.Arguments.Count) != signature || callers.Contains(call))
                    {
                        continue;
                    }

                    if (owner.IsDeclaredNative((caller.Name, caller.Arity))
                        || ReadMonitorForward(caller) is not { } forward || !ReferenceEquals(forward.Tail, call))
                    {
                        return null;
                    }

                    initialized = true;
                }
            }

            return initialized ? new CorrelatedDispatch(
                width,
                exit,
                result,
                envelope,
                branches.Values.OrderByDescending(branch => branch.Key, MapExpressionKeyOrder).ToArray()
            ) : null;
        }

        private void EmitCorrelatedDispatch(CorrelatedDispatch plan)
        {
            int scan = Label();
            int terminal = Label();
            int grouped = Label();
            var branches = plan.Branches.Select(branch => (
                Arm: branch,
                Target: Label(),
                Nested: Enumerable.Range(0, branch.ExtraLabels).Select(_ => Label()).ToArray()
            )).ToArray();
            int retry = Label();
            int wait = Label();

            EmitGeneralFrame(2, initializedByMoves: 2, slots: DispatchFrame);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                DispatchMonitor
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                DispatchPeer
            );
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(retry, [(3, grouped), (plan.ExitWidth, terminal)]);

            // Deferring the final field until after the tests keeps the
            // received tuple as the only live X root across the heap check.
            Mark(terminal);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, plan.ExitTag.Name, retry);
            EmitReceiveCompare(
                2,
                DispatchMonitor,
                retry,
                reference: true
            );
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(ReceiveMarkerClear, YRegisterTag, DispatchMonitor);
            owner.EmitTuplePart(0, plan.ExitWidth - 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(plan.ResultTag.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(DispatchFrame);

            // Each inner tag owns a disjoint branch. Only test the repeated
            // sender after its payload pattern succeeds. All failures retry.
            Mark(grouped);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomTest(1, plan.Envelope.Name, retry);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                retry
            );
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitAritySelect(1, branches.Length, retry);
            foreach (var (arm, target, _) in branches.Reverse())
            {
                owner.LiteralOperand(arm.Key);
                owner.Operand(LabelTag, target);
            }

            foreach (var (arm, target, nested) in branches)
            {
                Mark(target);
                if (arm.PayloadWidth > 0)
                {
                    EmitTupleShapeTest(
                        XRegisterTag,
                        0,
                        arm.PayloadWidth,
                        retry
                    );
                }

                EmitReceiveCompare(
                    2,
                    DispatchPeer,
                    retry,
                    reference: false
                );
                arm.Emit(nested);
            }

            EmitWaitEdges(scan, retry, wait);
        }

        private CorrelatedBranch? ReadCorrelatedBranch(
            Atom key,
            Pattern payload,
            Expr.Sequence body,
            Pattern.Variable peer,
            Pattern.Variable reference,
            string loop,
            HashSet<Expr.Call> callers
        )
        {
            if (body.Items is
                [
                    Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.Demonitor,
                    Arguments: [Expr.Variable token, var options]
                } release,
                    var continuation
                ] && token.Name == reference.Name && owner.ResolvesErlangBif(release)
                && AttributeLiteral.TryNormalizeConstant(options, out Term optionList))
            {
                return ReadReleasedDispatch(
                    key,
                    payload,
                    peer,
                    reference,
                    release,
                    optionList,
                    continuation
                );
            }

            if (payload is not Pattern.Variable input || !DistinctBindings(peer, reference, input)
                || body.Items is not [.., Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable destination, Expr.Variable forwarded]
                } repeat] || repeat.Function != loop || destination.Name != peer.Name || forwarded.Name != reference.Name)
            {
                return null;
            }

            callers.Add(repeat);
            if (body.Items is
                [
                Expr.Receive
                {
                    Timeout: null, After: null, Clauses:
                    [
                        {
                            Guard: null,
                            Patterns: [Pattern.Variable bound],
                            Body: Expr.Sequence { Items: [Expr.Binary send, Expr.Literal] }
                        }
                    ]
                },
                _
                ]
                && bound.Name == input.Name && ReadReply(send, null, DispatchPeer - 1) is { } ack)
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    3,
                    false,
                    labels =>
                    {
                        SavePayload(DispatchScratch);
                        int scan = labels[0];
                        int retry = labels[1];
                        int wait = labels[2];
                        Mark(scan);
                        owner.Op(LoopReceive, LabelTag, wait);
                        owner.Operand(XRegisterTag, 0);
                        EmitReceiveCompare(
                            0,
                            DispatchScratch,
                            retry,
                            reference: false
                        );
                        owner.Op(TestHeap, BeamWire.UnsignedTag, ack.Constructions.Sum(item => item.HeapWords));
                        owner.Operand(BeamWire.UnsignedTag, ack.Live);
                        owner.instructions.WriteByte(RemoveMessage);
                        EmitCallArgumentConstructions(
                            ack,
                            -1,
                            heapChecked: true,
                            afterConstruction: () => EmitRangeTrim(1, DispatchFrame - 1)
                        );
                        EmitMessageSource(send, location);
                        Repeat(1);
                        EmitWaitEdges(scan, retry, wait);
                    }
                );
            }

            if (body.Items is
                [
                    Expr.Match { Pattern: Pattern.Variable output, Value: Expr.Call invoke },
                    Expr.Binary response,
                    _
                ]
                && DistinctBindings(
                    peer,
                    reference,
                    input,
                    output
                )
                && ReadEntryCall(invoke, [input.Name]) is { } producer
                && ReadReply(response, output.Name, DispatchPeer) is { } reply)
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    0,
                    false,
                    _ =>
                    {
                        owner.instructions.WriteByte(RemoveMessage);
                        EmitEntryCall(producer);
                        EmitCallArgumentConstructions(reply, -1);
                        EmitMessageSource(response, CallLocation(invoke, location));
                        Repeat(0);
                    }
                );
            }

            return null;

            CallArgumentConstructions? ReadReply(Expr.Binary operation, string? result, int slot)
            {
                if (operation is not { Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Tuple tuple }
                    || target.Name != peer.Name)
                {
                    return null;
                }

                var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
                if (result is not null)
                {
                    inputs.Add(result, 0);
                }

                return ReadCallArgumentConstructions(
                    [target, tuple],
                    -1,
                    new Dictionary<string, int>(StringComparer.Ordinal) { [peer.Name] = slot },
                    inputs: inputs,
                    isSelf: IsReceiverSelf
                );
            }

            void Repeat(int trimmed)
            {
                owner.EmitOrderedTailMoves([], [], [(0, DispatchPeer - trimmed), (1, DispatchMonitor - trimmed)]);
                EmitPreparedFrameTail(
                    new EntryCall(
                        repeat,
                        null,
                        [],
                        []
                    ),
                    location,
                    DispatchFrame - trimmed
                );
            }
        }

        private void SavePayload(int slot)
        {
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                slot
            );
            owner.instructions.WriteByte(RemoveMessage);
        }

        private CorrelatedBranch? ReadReleasedDispatch(
            Atom key,
            Pattern payload,
            Pattern.Variable peer,
            Pattern.Variable reference,
            Expr.Call release,
            Term options,
            Expr continuation
        )
        {
            if (payload is Pattern.Variable input && DistinctBindings(input, peer, reference)
                && continuation is Expr.Case
                {
                    Value: Expr.Variable value,
                    Clauses:
                    [
                    { Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Call call },
                    { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable returned }
                    ]
                }
                && value.Name == input.Name
                && fallback.Name == VariableScopeNames.Wildcard && returned.Name == value.Name
                && HasTupleTag(tuple, out Atom tag)
                && tuple.Items.Count > 1 && tuple.Items.Count < FirstReservedXRegister
                && tuple.Items.Skip(1).All(item => item is Erlang.Pattern.Variable)
                && DistinctBindings([peer, reference, input, .. tuple.Items.Skip(1).Cast<Pattern.Variable>()])
                && tuple.Items.Count == call.Arguments.Count + 1
                && call.Arguments.OfType<Expr.Variable>().Select(argument => argument.Name)
                    .SequenceEqual(tuple.Items.Skip(1).Cast<Pattern.Variable>().Select(item => item.Name))
                && TryResolveOrdinaryCallTarget(call, out string? module)
                && (module is null || !IsTrappingTailBif(module, call.Function, call.Arguments.Count)))
            {
                return new CorrelatedBranch(
                    key,
                    0,
                    1,
                    true,
                    labels =>
                    {
                        Release();
                        owner.EmitRecordTest(
                            labels[0],
                            YRegisterTag,
                            DispatchPeer,
                            tag,
                            tuple.Items.Count
                        );
                        for (int field = 0; field < call.Arguments.Count; field++)
                        {
                            owner.EmitTuplePart(
                                DispatchPeer,
                                field + 1,
                                field,
                                YRegisterTag
                            );
                        }

                        Tail(call, module);
                        Mark(labels[0]);
                        owner.MoveToX0(YRegisterTag, DispatchPeer);
                        owner.EmitFrameReturn(DispatchFrame);
                    }
                );
            }

            if (payload is not Pattern.Tuple fields || fields.Items.Count != DispatchFrame
                || !fields.Items.All(item => item is Erlang.Pattern.Variable)
                || !DistinctBindings([peer, reference, .. fields.Items.Cast<Pattern.Variable>()])
                || continuation is not Expr.Call { Arguments: [Expr.Call { DynamicRemote: false, Module: not null } inner, Expr.List] } outer
                || !TryResolveOrdinaryCallTarget(outer, out string? target, allowControlTransfer: true)
                || target is not null && IsTrappingTailBif(target, outer.Function, outer.Arguments.Count))
            {
                return null;
            }

            string[] names = fields.Items.Cast<Pattern.Variable>().Select(variable => variable.Name).ToArray();
            if (!inner.Arguments.OfType<Expr.Variable>().Select(argument => argument.Name).SequenceEqual(names)
                || inner.Arguments.Count != names.Length)
            {
                return null;
            }

            // The peer and reference are dead after demonitor. Assign fields
            // to those free slots, consuming the source on its final read.
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            var loads = new List<(int Destination, int Source)>();
            for (int index = 0; index < names.Length; index++)
            {
                int slot = index == names.Length - 1 ? DispatchPeer : DispatchMonitor - index;
                saved.Add(names[index], slot);
                loads.Add((index, slot));
            }

            if (ReadCallArgumentConstructions(outer.Arguments, 0, saved) is not { } arguments)
            {
                return null;
            }

            return new CorrelatedBranch(
                key,
                fields.Items.Count,
                0,
                true,
                _ =>
                {
                    Release();
                    foreach (var (field, slot) in loads)
                    {
                        owner.Op(GetTupleElement, YRegisterTag, DispatchPeer);
                        owner.Operand(BeamWire.UnsignedTag, field);
                        owner.Operand(YRegisterTag, slot);
                    }

                    owner.EmitOrderedTailMoves([], [], loads);
                    owner.EmitCallLine(inner, CallLocation(release, location));
                    Call(inner.Module, inner.Function, inner.Arguments.Count);
                    EmitCallArgumentConstructions(arguments, 0);
                    EmitPreparedFrameTail(
                        new EntryCall(
                            outer,
                            target,
                            [],
                            []
                        ),
                        CallLocation(inner, location),
                        DispatchFrame
                    );
                }
            );

            void Release()
            {
                SavePayload(DispatchPeer);
                owner.EmitConstant(options, 1);
                owner.MoveToX0(YRegisterTag, DispatchMonitor);
                owner.EmitCallLine(release, location);
                Call(ErlangModuleNames.Module, release.Function, release.Arguments.Count);
                owner.Op(ReceiveMarkerClear, YRegisterTag, DispatchMonitor);
            }

            void Tail(Expr.Call tail, string? remote)
            {
                EmitPreparedFrameTail(
                    new EntryCall(
                        tail,
                        remote,
                        [],
                        []
                    ),
                    CallLocation(release, location),
                    DispatchFrame
                );
            }
        }

        private bool TryEmitTimedProcessMonitor(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Variable immediateTarget, Erlang.Pattern.Variable immediateTimeout],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable immediateTest, Right: Expr.Literal { Value: Integer equality } },
                    Body: Expr.Sequence direct
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable target, Erlang.Pattern.Variable timeout],
                    Body: Expr.Sequence monitored
                }
                ]
                || !DistinctBindings(immediateTarget, immediateTimeout) || !DistinctBindings(target, timeout)
                || immediateTest.Name != immediateTimeout.Name
                || ReadEffects(direct) is not
                [
                    Expr.Call
                {
                    Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                    Arguments: [Expr.Variable directTarget, var directArgument]
                } stopDirect,
                    Expr.Literal directResult
                ]
                || directTarget.Name != immediateTarget.Name
                || !AttributeLiteral.TryNormalizeConstant(directArgument, out Term directOption)
                || ReadEffects(monitored) is not
                [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable reference,
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.Monitor, DynamicRemote: false,
                        Arguments: [Expr.Literal { Value: Atom { Name: "process" } category }, Expr.Variable monitorTarget]
                    } monitor
                },
                    Expr.Call
                {
                    Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                    Arguments: [Expr.Variable stopTarget, var stopArgument]
                } stop,
                    Expr.Receive
                {
                    Clauses:
                        [
                        {
                            Guard: null,
                            Patterns:
                                [
                                    Erlang.Pattern.Tuple
                                {
                                    Items:
                                        [
                                            Erlang.Pattern.Literal { Value: Atom { Name: "DOWN" } notification },
                                            Erlang.Pattern.Variable matchedReference,
                                            Erlang.Pattern.Literal { Value: Atom messageCategory },
                                            Erlang.Pattern.Variable matchedTarget,
                                            Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }
                                        ]
                                }
                                ],
                            Body: var receivedBody
                        }
                        ],
                    Timeout: Expr.Variable delay, After: Expr.Sequence expired
                }
                ]
                || !DistinctBindings(target, timeout, reference) || target.Name != monitorTarget.Name
                || target.Name != stopTarget.Name || target.Name != matchedTarget.Name || reference.Name != matchedReference.Name
                || !ReadResult(receivedBody, out Term received)
                || !category.Equals(messageCategory) || timeout.Name != delay.Name
                || !owner.ResolvesErlangBif(monitor)
                || !AttributeLiteral.TryNormalizeConstant(stopArgument, out Term stopOption)
                || ReadEffects(expired) is not
                [
                    Expr.Call
                {
                    Function: AutoImportNames.Demonitor, DynamicRemote: false,
                    Arguments: [Expr.Variable discardReference, var discardOptions]
                } cleanup,
                    var expirationResult
                ]
                || !AttributeLiteral.TryNormalizeConstant(expirationResult, out Term expiration)
                || discardReference.Name != reference.Name || !owner.ResolvesErlangBif(cleanup)
                || !AttributeLiteral.TryNormalizeConstant(discardOptions, out Term cleanupOptions)
                || !HasGuardedProcessEntry(function))
            {
                return false;
            }

            const int referenceSlot = 0;
            const int timeoutSlot = 1;
            const int targetSlot = 2;
            const int frame = 3;
            int fallback = Label();
            int scan = Label();
            int skip = Label();
            int wait = Label();

            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(equality);
            EmitFrameAllocation(1, 0);
            owner.EmitConstant(directOption, 1);
            owner.EmitCallLine(stopDirect, location);
            owner.EmitStaticRemoteCall(stopDirect);
            owner.EmitConstant(directResult.Value, 0);
            owner.EmitFrameReturn(0);

            Mark(fallback);
            EmitFrameAllocation(2, frame);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                timeoutSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                targetSlot
            );
            owner.Op(ReceiveMarkerReserve, YRegisterTag, referenceSlot);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(category, 0);
            owner.EmitCallLine(monitor, location);
            Call(ErlangModuleNames.Module, monitor.Function, 2);
            owner.Op(ReceiveMarkerBind, YRegisterTag, referenceSlot);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                referenceSlot
            );
            owner.MoveRegister(
                YRegisterTag,
                targetSlot,
                XRegisterTag,
                0
            );
            owner.EmitConstant(stopOption, 1);
            var previous = CallLocation(monitor, location);
            owner.EmitCallLine(stop, previous);
            owner.EmitStaticRemoteCall(stop);
            owner.Op(ReceiveMarkerUse, YRegisterTag, referenceSlot);

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                5,
                notification,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitTuplePart(0, 3, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(messageCategory);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(referenceSlot, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(targetSlot, PidTypeBits, registerTag: YRegisterTag);
            owner.Op(ReceiveMarkerClear, YRegisterTag, referenceSlot);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(received, 0);
            owner.EmitFrameReturn(frame);

            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.Operand(YRegisterTag, timeoutSlot);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(cleanupOptions, 1);
            owner.MoveRegister(
                YRegisterTag,
                referenceSlot,
                YRegisterTag,
                targetSlot
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(cleanup, CallLocation(stop, previous));
            Call(ErlangModuleNames.Module, cleanup.Function, 2);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.EmitConstant(expiration, 0);
            owner.EmitFrameReturn(1);

            return true;

            static bool ReadResult(Expr body, out Term value)
            {
                Expr result = body is Expr.Sequence sequence
                    && sequence.Items.Take(sequence.Items.Count - 1).All(item => item is Expr.Literal)
                    ? sequence.Items[^1] : body;

                return AttributeLiteral.TryNormalizeConstant(result, out value);
            }

            static Expr[] ReadEffects(Expr.Sequence sequence) =>
                [.. sequence.Items.SkipLast(1).Where(item => item is not Expr.Literal), sequence.Items[^1]];
        }

        private bool HasGuardedProcessEntry(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
                call.Arguments[0] is Expr.Variable forwarded
                && caller.Clauses.Any(clause => IsGuardedTail(clause.Body, call, forwarded.Name))
            );

        private bool IsGuardedTail(Expr body, Expr.Call tail, string name)
        {
            Expr value = body is Expr.Sequence sequence && sequence.Items.Take(sequence.Items.Count - 1).All(item => item is Expr.Literal)
                ? sequence.Items[^1] : body;

            return value is Expr.Case decision && decision.Clauses.Any(branch =>
                ReferenceEquals(branch.Body, tail) && branch.Patterns is [Erlang.Pattern.Variable parameter] && parameter.Name == name
                && branch.Guard is Expr.Call { Function: AutoImportNames.IsPid, Arguments: [Expr.Variable tested] } test
                && tested.Name == name && owner.ResolvesErlangBif(test));
        }
    }
}
