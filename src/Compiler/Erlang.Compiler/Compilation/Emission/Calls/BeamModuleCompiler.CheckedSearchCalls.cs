using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FilteredSearch(
            Expr.Call Prepare,
            Expr.Call Measure,
            Term Excluded,
            Expr.Call Attempt,
            Atom Accepted,
            Atom Miss
        );

        private FilteredSearch? ReadFilteredSearch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable h], Tail: Pattern.Variable t },
                    Pattern.Variable limit, Pattern.Variable state], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable candidate, Value: Expr.Call
                            { Arguments: [Expr.Variable head, Expr.Variable parameter] } prepare
                        },
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable measured] } measure, Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal excluded], Body: var skip },
                            {
                                Patterns: [Pattern.Variable bound], Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.GreaterOrEqual,
                                    Left: Expr.Variable v, Right: Expr.Variable threshold
                                },
                                Body: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Variable checkedValue] } attempt,
                                    Clauses: [
                                    { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable result },
                                    { Guard: null, Patterns: [var rejected], Body: var retry }]
                                }
                            },
                            { Guard: null, Patterns: [var below], Body: var next }]
                        }]
                    }
                },
                { Guard: null, Patterns: [var nil, var unused, var rest], Body: Expr.Literal { Value: Atom miss } }]
                || !TryReadPatternAlias(alias, out var retained, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var field] }
                || !IsWildcard(field) || !IsWildcard(rejected) || !IsWildcard(below) || !IsEmptyListPattern(nil)
                || !IsWildcard(unused) || !IsWildcard(rest) || !DistinctBindings(
                    h,
                    t,
                    limit,
                    state,
                    candidate,
                    bound,
                    retained
                )
                || head.Name != h.Name || parameter.Name != state.Name || measured.Name != candidate.Name
                || v.Name != bound.Name || limit.Name != threshold.Name || checkedValue.Name != candidate.Name
                || result.Name != retained.Name || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(measure, out _) || !TryResolveOrdinaryCallTarget(attempt, out _))
            {
                return null;
            }

            foreach (Expr edge in new[] { skip, retry, next })
            {
                if (edge is not Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable tail, Expr.Variable minimum, Expr.Variable keep]
                    } recurse
                    || recurse.Function != function.Name || tail.Name != t.Name || minimum.Name != limit.Name || keep.Name != state.Name)
                {
                    return null;
                }
            }

            // The only normal exits are the original tagged pair and a single
            // atom. The common recursive continuation introduces no new value.
            return new(
                prepare,
                measure,
                excluded.Value,
                attempt,
                tag,
                miss
            );
        }

        private bool TryEmitFilteredSearch(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Arity == 4)
            {
                return TryEmitCheckedSearchResult(function);
            }

            if (function.Arity != 3 || ReadFilteredSearch(function) is not { } plan
                || !entries.TryGetValue((function.Name, 3), out int entry))
            {
                return false;
            }

            int retry = Label();
            int empty = Label();
            owner.Op(IsNonemptyList, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var previous = EmitBranchCall(plan.Prepare, location);
            SaveOutgoingX(0, 0);
            previous = EmitBranchCall(plan.Measure, previous);
            owner.Op(ExactNotEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Excluded);
            owner.Op(IsGreaterOrEqual, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            EmitBranchCall(plan.Attempt, previous);
            owner.EmitCatchTagTest(0, plan.Accepted.Name, retry);
            owner.EmitFrameReturn(4);
            Mark(retry);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 4);
            Mark(empty);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.EmitLiteralReturn(plan.Miss);

            return true;
        }

        private bool TryEmitCheckedSearchResult(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable expected, Pattern.Variable bound, Pattern.Variable source],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable parameter, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.List { Tail: null, Items: [Expr.Variable head, var suffix] }]
                            } prepare
                        },
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable candidates, Expr.Variable threshold, Expr.Variable state]
                            } search,
                            Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }], Body: Expr.Literal absent },
                            {
                                Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom quick }, Pattern.Variable value] }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable check,
                                    Right: Expr.Literal { Value: Atom bypass }
                                }, Body: var simple
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable item] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match { Pattern: Pattern.Variable current, Value: Expr.Call { Arguments: [] } version },
                                        Expr.Case
                                    {
                                        Value: Expr.Call { Arguments: [Expr.Variable resource, var key] } lookup,
                                        Clauses: [
                                        {
                                            Guard: null, Patterns: [Pattern.List
                                            {
                                                Tail: null, Items: [Pattern.Tuple
                                                {
                                                    Items: [
                                                    var ignored, Pattern.Tuple { Items: [Pattern.Variable left, Pattern.Variable right] }]
                                                }]
                                            }],
                                            Body: var accept
                                        },
                                        {
                                            Guard: null, Patterns: [var other], Body: Expr.Sequence
                                            {
                                                Items: [
                                                    Expr.Call { Arguments: [Expr.Variable stale] } release, Expr.Literal reject]
                                            }
                                        }]
                                    }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    expected,
                    bound,
                    source,
                    parameter,
                    item,
                    current
                )
                || !DistinctBindings(
                    input,
                    expected,
                    bound,
                    source,
                    parameter,
                    value
                )
                || !IsWildcard(ignored) || !IsWildcard(other) || head.Name != input.Name || candidates.Name != source.Name
                || threshold.Name != bound.Name || state.Name != parameter.Name || check.Name != expected.Name
                || resource.Name != item.Name || stale.Name != item.Name || left.Name != current.Name || right.Name != expected.Name
                || !tag.Equals(quick) || !IsRebuilt(simple, tag, value) || !IsRebuilt(accept, tag, item)
                || !missing.Equals(absent.Value) || !missing.Equals(reject.Value)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(version, out _)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(release, out _)
                || !AttributeLiteral.TryNormalizeConstant(suffix, out Term end)
                || !AttributeLiteral.TryNormalizeConstant(key, out Term identifier)
                || !localFunctions.TryGetValue((search.Function, 3), out var callee)
                || owner.IsDeclaredNative((search.Function, 3)) || ReadFilteredSearch(callee) is not { } result
                || !result.Accepted.Equals(tag) || !result.Miss.Equals(missing))
            {
                return false;
            }

            int validate = Label();
            int invalid = Label();
            int miss = Label();
            EmitFrameAllocation(4, 4, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Term.List(end));
            owner.Operand(XRegisterTag, 0);
            var previous = EmitBranchCall(prepare, location);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1, 2]);
            previous = EmitBranchCall(search, previous);
            SaveOutgoingX(0, 2);
            owner.Op(IsTuple, LabelTag, miss);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(ExactEqualTest, LabelTag, validate);
            owner.Operand(YRegisterTag, 3);
            owner.LiteralOperand(bypass);
            owner.EmitFrameReturn(4);
            Mark(validate);
            previous = EmitBranchCall(version, previous);
            EmitSavedTuplePart(
                2,
                1,
                YRegisterTag,
                1
            );
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 0);
            owner.EmitConstant(identifier, 1);
            previous = EmitBranchCall(lookup, previous);
            owner.Op(IsNonemptyList, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(1, 2, invalid);
            owner.EmitTuplePart(1, 1, 1);
            EmitTupleArityGuard(1, 2, invalid);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTuplePart(1, 0, 0);
            EmitReceiveCompare(
                0,
                0,
                invalid,
                reference: false
            );
            owner.EmitTuplePart(1, 1, 0);
            EmitReceiveCompare(
                0,
                3,
                invalid,
                reference: false
            );
            ReloadOutgoingY(2, 0);
            owner.EmitFrameReturn(4);
            Mark(invalid);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(4, 0);
            EmitBranchCall(release, previous);
            owner.EmitConstant(missing, 0);
            owner.EmitFrameReturn(0);
            Mark(miss);
            owner.EmitConstant(missing, 0);
            owner.EmitFrameReturn(4);

            return true;

            static bool IsRebuilt(Expr expression, Atom tag, Pattern.Variable variable) =>
                expression is Expr.Tuple { Items: [Expr.Literal literal, Expr.Variable output] }
                && literal.Value.Equals(tag) && variable.Name == output.Name;
        }

        private bool TryEmitDictionaryContinuations(FunctionDefinition function)
        {
            if (function.Arity != 1 || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence sequence
                }] || IsWildcard(input))
            {
                return false;
            }

            return TryEmitDefaultedClosure(input, sequence)
                || owner.ReceiveOptimizationEnabled && CanUseEntryTypeFacts() && TryEmitCorrelatedDictionarySend(input, sequence);
        }

        private bool TryEmitDefaultedClosure(Pattern.Variable input, Expr.Sequence sequence)
        {
            if (sequence.Items is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable selected, Value: Expr.Case
                    {
                        Value: Expr.Variable value, Clauses: [
                        { Guard: null, Patterns: [var empty], Body: var initial },
                        {
                            Guard: null, Patterns: [Pattern.List { Items: [var h], Tail: Pattern.Variable t }],
                            Body: Expr.Variable keep
                        }]
                    } decision
                },
                Expr.Match
                {
                    Pattern: Pattern.Variable caller, Value: Expr.Call
                    { DynamicRemote: false, Function: AutoImportNames.Self or AutoImportNames.Node, Arguments: [] } self
                },
                Expr.Match
                {
                    Pattern: Pattern.Literal { Value: Atom expected }, Value: Expr.Call
                    { DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup
                } assertion,
                Expr.Call
                {
                    Arguments: [Expr.Literal slot, Expr.Call
                    { Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns: [] }, ..] } closure] } launch]
                } store,
                Expr.Literal result]
                || !DistinctBindings(input, selected, caller) || value.Name != input.Name || keep.Name != input.Name
                || !IsEmptyListPattern(empty) || !IsWildcard(h) || !IsWildcard(t)
                || !AttributeLiteral.TryNormalizeConstant(initial, out Term fallback)
                || !owner.ResolvesErlangBif(self) || !owner.ResolvesErlangBif(lookup)
                || !TryResolveOrdinaryCallTarget(launch, out _) || !TryResolveOrdinaryCallTarget(store, out _))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [input.Name] = Nil.Value,
                [selected.Name] = Nil.Value,
                [caller.Name] = Nil.Value
            };
            var captures = ClosureCaptures.Capture(closure, bindings);
            if (captures.Count != 2 || !captures.ContainsKey(selected.Name) || !captures.ContainsKey(caller.Name))
            {
                return false;
            }

            int nil = Label();
            int join = Label();
            int failed = Label();
            int invalid = Label();
            owner.Op(IsNonemptyList, LabelTag, nil);
            owner.Operand(XRegisterTag, 0);
            JumpTo(join);
            Mark(nil);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(fallback, 0);
            Mark(join);

            // Both BIFs preserve the selected value. Keep the failed value
            // available for badmatch without committing a frame on that edge.
            EmitNullaryValue(self, 1);
            owner.EmitDictionaryLookup(2, key.Value);
            owner.EmitAtomTest(2, expected.Name, failed);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(captures.Count, 2, 1);
            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [selected.Name] = 0, [caller.Name] = 1 };
            EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
            var previous = EmitBranchCall(launch, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(slot.Value, 0);
            EmitBranchCall(store, previous);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn();
            Mark(failed);
            EmitAccumulatorMatchFailure(
                assertion,
                lookup,
                XRegisterTag,
                2
            );
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitCorrelatedDictionarySend(Pattern.Variable input, Expr.Sequence sequence)
        {
            if (sequence.Items is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable receiver, Value: Expr.Call
                    { DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } read
                },
                Expr.Match
                {
                    Pattern: Pattern.Variable reference, Value: Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.Monitor,
                        Arguments: [Expr.Literal category, Expr.Variable target]
                    } monitor
                },
                Expr.Binary
                {
                    Operator: ErlangOperators.Send,
                    Left: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal destination] } reread,
                    Right: Expr.Tuple
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Variable sent, Expr.Call
                            { DynamicRemote: false, Function: AutoImportNames.Self, Arguments: [] } self]
                        }, Expr.Variable request]
                    }
                } send,
                Expr.Receive
                {
                    Timeout: null, After: null, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Tuple
                            { Items: [Pattern.Variable token, Pattern.Literal { Value: Atom tag }] }, Pattern.Variable reply]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Demonitor,
                                Arguments: [Expr.Variable clear, var options]
                            } demonitor, Expr.Variable answer]
                        }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom notification },
                        Pattern.Variable match, var first, var second, Pattern.Variable reason]
                        }],
                        Body: Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.Exit or AutoImportNames.Error,
                            Arguments: [Expr.Tuple { Items: [Expr.Literal failure, Expr.Variable detail] }]
                        } fail
                    }]
                }]
                || !DistinctBindings(
                    input,
                    receiver,
                    reference,
                    reply
                ) || !DistinctBindings(
                    input,
                    receiver,
                    reference,
                    reason
                )
                || !IsWildcard(first) || !IsWildcard(second) || target.Name != receiver.Name || sent.Name != reference.Name
                || request.Name != input.Name || token.Name != reference.Name || match.Name != reference.Name
                || clear.Name != reference.Name || answer.Name != reply.Name || detail.Name != reason.Name
                || !AttributeLiteral.TryNormalizeConstant(options, out Term flags)
                || !owner.ResolvesErlangBif(read) || !owner.ResolvesErlangBif(reread) || !owner.ResolvesErlangBif(self)
                || !owner.ResolvesErlangBif(monitor) || !owner.ResolvesErlangBif(demonitor) || !owner.ResolvesErlangBif(fail))
            {
                return false;
            }

            // Both receive arms compare a subterm to the same fresh reference.
            // Do not reuse the value of get/1 across the monitor call.
            const int marker = 0;
            const int requestSlot = 1;
            const int referenceSlot = requestSlot;
            const int frame = 2;
            EmitFrameAllocation(1, frame);
            SaveOutgoingX(0, requestSlot);
            owner.EmitDictionaryLookup(0, key.Value);
            owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(category.Value, 0);
            var previous = EmitBranchCall(monitor, location);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitDictionaryLookup(1, destination.Value);
            EmitNullaryValue(self, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, requestSlot);
            owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, referenceSlot);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitSlotKills([marker]);
            EmitMessageSource(send, previous);

            int loop = Label();
            int failed = Label();
            int success = Label();
            int skip = Label();
            int wait = Label();
            owner.Op(ReceiveMarkerUse, YRegisterTag, referenceSlot);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, success), (5, failed)]);
            Mark(failed);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, notification.Name, skip);
            EmitReceiveCompare(
                2,
                referenceSlot,
                skip,
                reference: true
            );
            EmitOwnedRecordHeap(3, 1);
            owner.Op(ReceiveMarkerClear, YRegisterTag, referenceSlot);
            owner.EmitTuplePart(0, 4, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(failure.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(fail, frame, location);
            Mark(success);
            owner.EmitTuplePart(0, 0, 1);
            EmitTupleArityGuard(1, 2, skip);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitAtomTest(1, tag.Name, skip);
            EmitReceiveCompare(
                2,
                referenceSlot,
                skip,
                reference: true
            );
            SaveOutgoingX(0, marker);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(flags, 1);
            ReloadOutgoingY(referenceSlot, 0);
            EmitBranchCall(demonitor, location);
            owner.Op(ReceiveMarkerClear, YRegisterTag, referenceSlot);
            EmitSavedTuplePart(
                marker,
                1,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(frame);
            EmitWaitEdges(loop, skip, wait);

            return true;
        }
    }
}
