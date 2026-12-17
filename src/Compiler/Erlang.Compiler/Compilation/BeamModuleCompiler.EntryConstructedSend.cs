using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDictionaryClosureBranch(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable captured,
                            Value: Expr.Call { Function: AutoImportNames.Self, DynamicRemote: false, Arguments: [] } self
                        },
                            Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.Get, DynamicRemote: false, Arguments: [Expr.Literal key] } lookup,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom expected }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Call
                                    {
                                        Arguments: [
                                                        Expr.Literal slot,
                                                        Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns: [] }, ..] } closure] } launch]
                                    } store,
                                                Expr.Literal result]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Call { Arguments: [] } fallback
                            }]
                        }]
                    }
                }
                || captured.Name == VariableScopeNames.Wildcard || captured.Name == other.Name
                || self.Module is not (null or ErlangModuleNames.Module) || lookup.Module is not (null or ErlangModuleNames.Module)
                || !owner.ResolvesErlangBif(self) || !owner.ResolvesErlangBif(lookup)
                || !TryResolveOrdinaryCallTarget(launch, out _) || !TryResolveOrdinaryCallTarget(store, out _)
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            // Neither self nor the dictionary lookup clobbers registers. Delay the frame until the arm that calls.
            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal) { [captured.Name] = Nil.Value };
            var captures = ClosureCaptures.Capture(closure, bindings);
            if (captures.Count != 1 || !captures.ContainsKey(captured.Name))
            {
                return false;
            }

            int otherBranch = Label();
            EmitNullaryValue(self, 0);
            owner.EmitDictionaryLookup(1, key.Value);
            owner.EmitAtomTest(1, expected.Name, otherBranch);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(captures.Count, 1, 1);
            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [captured.Name] = 0 };
            EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
            var at = EmitBranchCall(launch, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(slot.Value, 0);
            EmitBranchCall(store, at);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn();
            Mark(otherBranch);
            EmitPreparedTail(fallback, location);

            return true;
        }

        private bool TryEmitKeyedPairScan(FunctionDefinition function, int failure)
        {
            if (owner.OnLoadFunction is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.Arity != 2
                || function.Clauses is not [
                { Guard: null, Patterns: [var empty, Pattern.Variable initial], Body: Expr.Variable original },
                {
                    Guard: null, Patterns: [Pattern.List
                    { Items: [Pattern.Tuple { Items: [Pattern.Variable field, Pattern.Variable payload] }], Tail: Pattern.Variable unused },
                        Pattern.Variable key], Body: var result
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable ignored], Tail: Pattern.Variable remaining }, Pattern.Variable next],
                    Body: Expr.Call { Module: null, DynamicRemote: false } loop
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(initial) || original.Name != initial.Name
                || field.Name != key.Name || !DistinctBindings(key, payload) || !IsWildcard(unused) && !DistinctBindings(key, payload, unused)
                || !DistinctBindings(remaining, next) || !IsWildcard(ignored) && !DistinctBindings(remaining, next, ignored)
                || loop.Function != function.Name || !MatchesVariables(loop.Arguments, remaining, next))
            {
                return false;
            }

            var calls = new List<Expr.Call>();
            while (result is Expr.Call { Arguments: [var argument] } call && TryResolveOrdinaryCallTarget(call, out _))
            {
                calls.Add(call);
                result = argument;
            }

            if (calls.Count < 2 || result is not Expr.List { Tail: null, Items: [Expr.Variable first, Expr.Variable second] }
                || first.Name != key.Name || second.Name != payload.Name)
            {
                return false;
            }

            int retry = Label();
            int nil = Label();
            owner.EmitNonemptyList(0, nil);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                2,
                retry
            );
            owner.EmitTuplePart(2, 0, 3);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);

            // The successful comparison kills the tail. Delay reading the
            // second element until after the collector and reuse that register.
            EmitFrameAllocation(4, 0, 2 * ConsHeapWords);
            owner.EmitTuplePart(2, 1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 0, 0);
            var at = location;
            for (int i = calls.Count - 1; i > 0; i--)
            {
                at = EmitBranchCall(calls[i], at);
            }

            EmitBranchTail(calls[0], 0, at);
            Mark(retry);
            EmitPreparedTail(loop, location);
            Mark(nil);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitCallerPair(
            Expr.Call self,
            int live,
            int argumentTag,
            int argument,
            int destination
        )
        {
            EmitNullaryValue(self, live);
            owner.EmitTupleHeader(XRegisterTag, 2, destination);
            owner.Operand(XRegisterTag, live);
            owner.Operand(argumentTag, argument);
        }

        private bool TryEmitDictionaryCast(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Send,
                            Left: Expr.Call { Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup,
                            Right: Expr.Tuple
                            {
                                Items: [
                                        Expr.Call { Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Self, Arguments: [] } self,
                                        Expr.Variable message]
                            }
                        } send,
                            Expr.Literal result]
                    }
                }
                || input.Name == VariableScopeNames.Wildcard || message.Name != input.Name
                || !owner.ResolvesErlangBif(lookup) || !owner.ResolvesErlangBif(self))
            {
                return false;
            }

            EmitFrameAllocation(1, 0, 3);
            owner.EmitDictionaryLookup(1, key.Value);
            EmitCallerPair(
                self,
                2,
                XRegisterTag,
                0,
                0
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitMessageSource(send, location);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private bool TryEmitDictionaryRequest(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable receiver,
                            Value: Expr.Call { Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable reference,
                            Value: Expr.Call
                            {
                                Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Monitor,
                                Arguments: [Expr.Literal category, Expr.Variable target]
                            } monitor
                        },
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable destination,
                            Right: Expr.Tuple
                            {
                                Items: [
                                        Expr.Call { Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Self, Arguments: [] } self,
                                        Expr.Variable message]
                            }
                        } send,
                            Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom replyTag }, Pattern.Variable reply] }],
                                Body: Expr.Variable answer
                            },
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple
                                {
                                    Items: [
                                                Pattern.Literal { Value: Atom notification }, Pattern.Variable token,
                                                Pattern.Literal { Value: Atom kind }, Pattern.Variable origin, Pattern.Variable reason]
                                }],
                                Body: Expr.Call
                                {
                                    Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Error,
                                    Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom error }, Expr.Variable detail] }]
                                } fail
                            }]
                        }]
                    }
                }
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
                || target.Name != receiver.Name || destination.Name != receiver.Name || message.Name != input.Name
                || answer.Name != reply.Name || token.Name != reference.Name || origin.Name != receiver.Name || detail.Name != reason.Name
                || !owner.ResolvesErlangBif(lookup) || !owner.ResolvesErlangBif(monitor)
                || !owner.ResolvesErlangBif(self) || !owner.ResolvesErlangBif(fail))
            {
                return false;
            }

            // The request dies when the pair is built, making its slot available for the monitor result.
            const int targetSlot = 0;
            const int requestSlot = 1;
            const int referenceSlot = requestSlot;
            const int frame = 2;
            EmitFrameAllocation(1, frame);
            SaveOutgoingX(0, requestSlot);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, lookup.Function, lookup.Arguments.Count));
            owner.LiteralOperand(key.Value);
            owner.Operand(YRegisterTag, targetSlot);
            ReloadOutgoingY(targetSlot, 1);
            owner.EmitConstant(category.Value, 0);
            var at = EmitBranchCall(monitor, location);
            EmitOwnedRecordHeap(3, 1);
            EmitCallerPair(
                self,
                1,
                YRegisterTag,
                requestSlot,
                1
            );
            SaveOutgoingX(0, referenceSlot);
            ReloadOutgoingY(targetSlot, 0);
            EmitMessageSource(send, at);

            // A reply need not contain the new reference. It can already be in the mailbox.
            int loop = Label();
            int failed = Label();
            int success = Label();
            int skip = Label();
            int wait = Label();
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                success,
                5,
                failed,
                skip
            );
            Mark(failed);
            for (int index = 0; index < 4; index++)
            {
                owner.EmitTuplePart(0, index, index + 1);
            }

            owner.EmitAtomTest(1, notification.Name, skip);
            owner.EmitAtomTest(3, kind.Name, skip);
            EmitReceiveCompare(
                2,
                referenceSlot,
                skip,
                true
            );
            EmitReceiveCompare(
                4,
                targetSlot,
                skip,
                false
            );
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 4, 0);
            owner.instructions.WriteByte(RemoveMessage);
            EmitResultWrapper(error, XRegisterTag, 0);
            EmitBranchTail(fail, frame, new BeamSourceLocation(location.File, send.SourceLine));
            Mark(success);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, replyTag.Name, skip);
            owner.EmitTuplePart(0, 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(frame);
            EmitWaitEdges(loop, skip, wait);

            return true;
        }

        private sealed record KeyedPairResult(
            Term? Literal,
            Expr.Binary? Arithmetic,
            Term? Suffix,
            Expr.Call[] Calls
        );

        private sealed record KeyedPairUpdate(Term Initial, Expr.Call Continue, Expr.Binary Arithmetic);

        private bool TryEmitKeyedPairBranches(FunctionDefinition function, Clause clause)
        {
            if (owner.OnLoadFunction is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || clause.Guard is not null
                || clause.Patterns is not [Pattern.Variable list, Pattern.Variable key]
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                        Arguments: [Expr.Variable query, Expr.Literal { Value: Integer position }, Expr.Variable input]
                    } lookup,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var missing },
                    { Patterns: [Pattern.Tuple { Items: [Pattern.Variable matched, Pattern.Variable value] }] } hit, ..]
                } decision
                || decision.Clauses.Count > 3 || position.Value != 1
                || !DistinctBindings(list, key, value) || key.Name != query.Name || list.Name != input.Name
                || key.Name != matched.Name)
            {
                return false;
            }

            // A successful keyfind is either false or a tuple. The BIF compares
            // numerically, so a repeated pattern variable still needs exact equality.
            var update = decision.Clauses.Count == 2 && hit.Guard is null
                ? ReadKeyedPairUpdate(
                    missing,
                    hit.Body,
                    key,
                    list,
                    value,
                    position
                ) : null;
            KeyedPairResult? absent = null;
            KeyedPairResult? accepted = null;
            KeyedPairResult? rejected = null;
            Expr.Binary? comparison = null;
            if (update is null)
            {
                if (hit.Guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual or ErlangOperators.LessOrEqual,
                        Left: Expr.Variable test, Right: Expr.Literal { Value: Integer limit }
                    } guard || test.Name != value.Name
                    || ReadKeyedPairResult(missing, key, null) is not { } miss
                    || ReadKeyedPairResult(hit.Body, key, value) is not { } success)
                {
                    return false;
                }

                comparison = guard;
                absent = miss;
                accepted = success;
                if (decision.Clauses.Count == 3)
                {
                    if (decision.Clauses[2] is not
                        {
                            Patterns: [Pattern.Tuple { Items: [Pattern.Variable same, Pattern.Variable other] }],
                            Guard: Expr.Binary { Left: Expr.Variable remaining, Right: Expr.Literal bound } complement
                        } alternative || !DistinctBindings(list, key, other) || key.Name != same.Name || remaining.Name != other.Name
                        || !bound.Value.Equals(limit)
                        || complement.Operator != (guard.Operator == ErlangOperators.GreaterOrEqual ? ErlangOperators.Less : ErlangOperators.Greater)
                        || ReadKeyedPairResult(alternative.Body, key, other) is not { } rest)
                    {
                        return false;
                    }

                    rejected = rest;
                }
            }

            int alternate = rejected is null ? 0 : Label();
            int noTuple = Label();
            int failure = Label();
            int keySlot = update is null ? 0 : 1;
            if (update is null)
            {
                EmitFrameAllocation(function.Arity, 1);
                SaveOutgoingX(1, keySlot);
            }
            else
            {
                EmitBranchFrame(function.Arity, 1);
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitConstant(position, 1);
            var at = EmitBranchCall(lookup, location);
            owner.Op(IsTuple, LabelTag, noTuple);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            if (update is not null)
            {
                SaveRequestField(0, 1, 0);
            }

            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, keySlot);
            if (update is not null)
            {
                EmitKeyedPairUpdate(
                    update,
                    position,
                    at,
                    noTuple
                );
            }
            else
            {
                // A partial guard needs the original scrutinee on failure.
                // Exhaustive complementary guards permit reuse of its register.
                int projected = rejected is null ? 1 : 0;
                owner.EmitTuplePart(0, 1, projected);
                owner.Op(IsGreaterOrEqual, LabelTag, rejected is null ? failure : alternate);
                var bound = (Integer)((Expr.Literal)comparison!.Right).Value;
                // beam_ssa_type keeps the cut itself on the greater side.
                // The projected term may still be a float or a non-number.
                long? lower = bound.Value >= -BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                    && bound.Value <= BeamBinaryExtractRangeLimits.MaximumEncodedInteger ? (long)bound.Value : null;
                if (comparison.Operator == ErlangOperators.GreaterOrEqual)
                {
                    owner.Operand(XRegisterTag, projected);
                    owner.LiteralOperand(bound);
                }
                else
                {
                    owner.LiteralOperand(bound);
                    owner.Operand(XRegisterTag, projected);
                }

                EmitKeyedPairResult(
                    accepted!,
                    projected,
                    at,
                    comparison.Operator == ErlangOperators.GreaterOrEqual ? lower : null
                );
                if (rejected is not null)
                {
                    Mark(alternate);
                    EmitKeyedPairResult(
                        rejected,
                        projected,
                        at,
                        comparison.Operator == ErlangOperators.LessOrEqual ? lower : null
                    );
                }

                Mark(noTuple);
                EmitKeyedPairResult(absent!, projected, at);
            }

            EmitBooleanCaseFailure(failure, CaseSourceLocation(decision));

            return true;
        }

        private KeyedPairResult? ReadKeyedPairResult(Expr expression, Pattern.Variable key, Pattern.Variable? value)
        {
            if (expression is Expr.Variable saved && saved.Name == key.Name)
            {
                return new(
                    null,
                    null,
                    null,
                    []
                );
            }

            if (TryFoldSourceConstant(expression, out var literal))
            {
                return new(
                    literal,
                    null,
                    null,
                    []
                );
            }

            var calls = new List<Expr.Call>();
            while (expression is Expr.Call { Arguments: [var argument] } call && TryResolveOrdinaryCallTarget(call, out _))
            {
                calls.Add(call);
                expression = argument;
            }

            if (calls.Count == 0 || expression is not Expr.List
                {
                    Tail: null, Items: [Expr.Variable first, var second]
                } || first.Name != key.Name)
            {
                return null;
            }

            calls.Reverse();
            if (TryFoldSourceConstant(second, out var suffix))
            {
                return new(
                    null,
                    null,
                    suffix,
                    calls.ToArray()
                );
            }

            return value is not null && ReadKeyedPairArithmetic(second, value) is { } step
                ? new(
                    null,
                    step,
                    null,
                    calls.ToArray()
                ) : null;
        }

        private static Expr.Binary? ReadKeyedPairArithmetic(Expr expression, Pattern.Variable value) =>
            expression is Expr.Binary
            {
                Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                Left: Expr.Variable projected, Right: Expr.Literal { Value: Integer }
            } operation && projected.Name == value.Name ? operation : null;

        private void EmitKeyedPairResult(
            KeyedPairResult result,
            int register,
            BeamSourceLocation at,
            long? lower = null
        )
        {
            if (result.Calls.Length == 0)
            {
                if (result.Literal is { } literal)
                {
                    owner.EmitConstant(literal, 0);
                }
                else
                {
                    ReloadOutgoingY(0, 0);
                }

                owner.EmitFrameReturn(1);

                return;
            }

            if (result.Arithmetic is { } step)
            {
                owner.EmitArithmeticLine(step.SourceLine, ref at);
                EmitCheckedArithmetic(step.Operator, register + 1);
                owner.EmitTypedRegister(register, AnyTypeBits, lower: lower);
                owner.LiteralOperand(((Expr.Literal)step.Right).Value);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            }
            else
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.Op(PutList, YRegisterTag, 0);
                owner.LiteralOperand(Term.List(result.Suffix!));
                owner.Operand(XRegisterTag, 0);
            }

            TrimConsumedInput(0);
            for (int i = 0; i < result.Calls.Length - 1; i++)
            {
                at = EmitBranchCall(result.Calls[i], at);
            }

            EmitBranchTail(result.Calls[^1], 0, at);
        }

        private KeyedPairUpdate? ReadKeyedPairUpdate(
            Expr missing,
            Expr body,
            Pattern.Variable key,
            Pattern.Variable list,
            Pattern.Variable value,
            Integer position
        )
        {
            if (missing is not Expr.List
                {
                    Items: [Expr.Tuple { Items: [Expr.Variable first, var seed] }], Tail: Expr.Variable original
                } || first.Name != key.Name || original.Name != list.Name || !TryFoldSourceConstant(seed, out var initial)
                || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable saved, Value: Expr.Call
                        { Arguments: [Expr.Variable query, Expr.Literal index, Expr.Variable input] } call
                    },
                    Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable matched, var amount] }], Tail: Expr.Variable tail }]
                }
                || !DistinctBindings(
                    key,
                    list,
                    value,
                    saved
                ) || !TryResolveOrdinaryCallTarget(call, out _)
                || query.Name != key.Name || !index.Value.Equals(position) || input.Name != list.Name
                || matched.Name != key.Name || tail.Name != saved.Name || ReadKeyedPairArithmetic(amount, value) is not { } step)
            {
                return null;
            }

            return new(initial, call, step);
        }

        private void EmitKeyedPairUpdate(
            KeyedPairUpdate update,
            Integer position,
            BeamSourceLocation at,
            int noTuple
        )
        {
            owner.EmitConstant(position, 1);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            TrimConsumedInput(2);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(update.Continue, at);
            var step = update.Arithmetic;
            owner.EmitArithmeticLine(step.SourceLine, ref at);
            EmitCheckedArithmetic(step.Operator, 1);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(((Expr.Literal)step.Right).Value);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            Mark(noTuple);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(update.Initial);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
        }

        private sealed record ProductSend(
            Atom Key,
            EntryCall Produce,
            int[] Saved,
            int Recipient,
            int Field,
            CallArgumentConstructions Message,
            Expr.Binary Send,
            Expr.Call? Resume
        );

        private ProductSend? ReadProductSend(Clause row, int column)
        {
            if (row.Guard is not null || row.Patterns[column] is not Erlang.Pattern.Literal { Value: Atom key }
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                        Value: Expr.Call produce
                    },
                        Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: Expr.Tuple tuple } send,
                        var rest]
                }
                || !HasOrdinaryClosedTryTarget(produce) || !HasFixedTupleCallResult(produce, 2))
            {
                return null;
            }

            var bindings = row.Patterns.OfType<Erlang.Pattern.Variable>().ToArray();
            if (bindings.Length != row.Patterns.Count - 1
                || !DistinctBindings([.. bindings.Where(v => !IsWildcard(v)), left, right]))
            {
                return null;
            }

            var parameters = row.Patterns.Select(p => p is Erlang.Pattern.Variable v ? v.Name : VariableScopeNames.Wildcard).ToArray();
            if (ReadEntryCall(produce, parameters) is not { } entry)
            {
                return null;
            }

            Expr.Call? resume = rest as Expr.Call;
            if (resume is not null && (!HasOrdinaryClosedTryTarget(resume) || resume.Arguments.Count != 1))
            {
                return null;
            }

            if ((resume?.Arguments[0] ?? rest) is not Expr.Variable remaining
                || remaining.Name != left.Name && remaining.Name != right.Name)
            {
                return null;
            }

            int field = remaining.Name == left.Name ? 1 : 0;
            string sent = field == 0 ? left.Name : right.Name;
            var reads = LocalFunctionEntries.Walk(tuple).OfType<Expr.Variable>().Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            if (!reads.Remove(sent) || reads.Contains(remaining.Name))
            {
                return null;
            }

            // Values read by the producer alone die at the call. Save only
            // the send operands and reuse the last slot for the tuple itself.
            reads.Add(to.Name);
            int[] saved = reads.Select(name => Array.IndexOf(parameters, name)).OrderDescending().ToArray();
            if (saved.Length == 0 || saved[^1] < 0)
            {
                return null;
            }

            var slots = saved.Select((input, slot) => (Name: parameters[input], Slot: slot))
                .ToDictionary(item => item.Name, item => item.Slot, StringComparer.Ordinal);
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal) { [sent] = 1 };
            if (ReadCallArgumentConstructions(
                [to, tuple],
                result: 0,
                saved: slots,
                inputs: inputs,
                preserveX0: true
            ) is not { } message)
            {
                return null;
            }

            return new(
                key,
                entry,
                saved,
                slots[to.Name],
                field,
                message,
                send,
                resume
            );
        }

        private bool TryEmitProductSends(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity >= FirstReservedXRegister
                || function.Clauses.Count < 3 || function.Clauses[^1] is not
                { Guard: null, Body: Expr.Variable returned } fallback
                || fallback.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(fallback.Patterns.Cast<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v)).ToArray()))
            {
                return false;
            }

            int unchanged = Array.FindIndex(fallback.Patterns.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == returned.Name);
            int column = Array.FindIndex(function.Clauses[0].Patterns.ToArray(), p => p is Erlang.Pattern.Literal);
            if (unchanged < 0 || column < 0)
            {
                return false;
            }

            var plans = new List<ProductSend>();
            var keys = new HashSet<Atom>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadProductSend(row, column) is not { } plan || !keys.Add(plan.Key))
                {
                    return false;
                }

                plans.Add(plan);
            }

            plans.Sort((a, b) => MapKeyOrder.Compare(b.Key, a.Key));
            var arms = plans.Select(plan => (Plan: plan, Label: Label())).ToArray();
            int miss = Label();
            EmitAtomMatrixSelection(column, miss, arms.Reverse().Select(arm => (arm.Plan.Key, arm.Label)));
            foreach (var (plan, start) in arms)
            {
                Mark(start);
                EmitFrameAllocation(function.Arity, plan.Saved.Length);
                for (int slot = 0; slot < plan.Saved.Length; slot++)
                {
                    SaveOutgoingX(plan.Saved[slot], slot);
                }

                EmitEntryCall(plan.Produce);
                EmitOwnedRecordHeap(plan.Message.Constructions.Sum(item => item.HeapWords), 1);
                owner.EmitTuplePart(0, plan.Field, 1);
                EmitCallArgumentConstructions(plan.Message, -1, heapChecked: true);
                int last = plan.Saved.Length - 1;
                if (plan.Recipient == last)
                {
                    owner.Op(Swap, YRegisterTag, last);
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    SaveOutgoingX(0, last);
                    ReloadOutgoingY(plan.Recipient, 0);
                }

                if (last != 0)
                {
                    EmitRangeTrim(last, 1);
                }

                EmitMessageSource(plan.Send, CallLocation(plan.Produce.Call, location));
                EmitSavedTuplePart(
                    0,
                    1 - plan.Field,
                    XRegisterTag,
                    0
                );
                if (plan.Resume is null)
                {
                    owner.EmitFrameReturn(1);
                }
                else
                {
                    EmitTerminalCallTail(
                        plan.Resume,
                        null,
                        true,
                        1
                    );
                }
            }

            Mark(miss);
            if (unchanged != 0)
            {
                owner.MoveToX0(XRegisterTag, unchanged);
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitMessagePaths(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (owner.OnLoadFunction is null && !owner.IsDeclaredNative((function.Name, function.Arity))
                && (TryEmitProductSends(function) || TryEmitProjectedReply(function, failure) || TryEmitBoundedListPrefix(function, failure) || TryEmitProjectedGenerator(function)
                    || TryEmitSingletonMapperInput(function, failure)
                    || TryEmitSingletonMapperResult(function, failure)))
            {
                return true;
            }

            if (function.Clauses is [{ Guard: null } clause]
                && (owner.OnLoadFunction is null && !owner.IsDeclaredNative((function.Name, function.Arity))
                    && (TryEmitMonitoredStateLoop(function, clause) || TryEmitDictionaryClosureBranch(clause) || TryEmitDictionaryRequest(clause) || TryEmitDictionaryCast(clause))
                    || TryEmitKeyedPairBranches(function, clause) || TryEmitClosedTupleKey(function, clause) || TryEmitBoundBifTuple(clause)
                    || TryEmitCheckedWait(clause) || TryEmitCorrelatedWait(clause)))
            {
                return true;
            }

            return TryEmitKeyedPairScan(function, failure) || TryEmitPairedAnnouncement(function, failure) || TryEmitPairRetry(function)
                || TryEmitTaggedConstruction(function, failure) || TryEmitMessageMatrix(function, failure);
        }

        private void EmitPreparedTail(Expr.Call call, BeamSourceLocation previous)
        {
            int arity = call.Arguments.Count;
            if (call.Module is null && entries.TryGetValue((call.Function, arity), out int entry))
            {
                EmitTailLocal(owner.LocalCallTarget(call.Function, arity, entry), arity, null);

                return;
            }

            owner.EmitCallLine(call, previous);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, arity);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module ?? owner.ResolveExternalModule(call.Function, arity)!, call.Function, arity));
        }

        private void EmitNullaryValue(Expr.Call call, int destination)
        {
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 0));
            owner.Operand(XRegisterTag, destination);
        }

        private bool IsImmediateBif(Expr expression) =>
            expression is Expr.Call { DynamicRemote: false, Function: AutoImportNames.Node or AutoImportNames.Self, Arguments: [] } call
            && owner.ResolvesErlangBif(call);

        private void EmitMessagePair(
            Atom tag,
            int kind,
            int input,
            int destination = 1
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 2, destination);
            owner.LiteralOperand(tag);
            owner.Operand(kind, input);
        }

        private void EmitMessageSource(Expr.Binary send, BeamSourceLocation previous)
        {
            owner.EmitArithmeticLine(send.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
        }

        private bool TryEmitClosedTupleKey(FunctionDefinition function, Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable key, ..] || clause.Body is not Expr.Call
                {
                    Arguments: [
                Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable first] }, ..]
                } call
                || first.Name != key.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || call.Arguments.Count != function.Arity || !clause.Patterns.All(p => p is Erlang.Pattern.Variable)
                || !DistinctBindings(clause.Patterns.Cast<Pattern.Variable>().ToArray())
                || !clause.Patterns.Skip(1).Cast<Pattern.Variable>().Select(p => p.Name)
                    .SequenceEqual(call.Arguments.Skip(1).Select(arg => (arg as Expr.Variable)?.Name))
                || owner.ReadResultAlternatives()?.ReadOnlyAtoms((function.Name, function.Arity), 0) is not { Count: 1 } atoms)
            {
                return false;
            }

            owner.EmitConstant(new TupleTerm([prefix.Value, atoms.Single()]), 0);
            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitBoundBifTuple(Clause clause)
        {
            if (clause.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call bif },
                Expr.Call { Arguments: [Expr.Tuple tuple] } tail]
                } || !IsImmediateBif(bif)
                || !TryResolveOrdinaryCallTarget(tail, out _) || !clause.Patterns.All(p => p is Erlang.Pattern.Variable)
                || !DistinctBindings([.. clause.Patterns.Cast<Pattern.Variable>(), binding]))
            {
                return false;
            }

            var names = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).Append(binding.Name).ToList();
            if (tuple.Items.Any(x => x is not Expr.Literal && (x is not Expr.Variable v || !names.Contains(v.Name))))
            {
                return false;
            }

            EmitOwnedRecordHeap(tuple.Items.Count + 1, clause.Patterns.Count);
            EmitNullaryValue(bif, clause.Patterns.Count);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Literal literal)
                {
                    owner.LiteralOperand(literal.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, names.IndexOf(((Expr.Variable)item).Name));
                }
            }

            EmitPreparedTail(tail, location);

            return true;
        }

        private bool TryEmitPairRetry(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }, Pattern.Variable arg],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable first, Expr.Literal module, Expr.Literal method, Expr.List
                        {
                            Tail: null,
                            Items: [Expr.Tuple { Items: [Expr.Literal prefix, Expr.Literal tag, Expr.Variable field, Expr.Variable last] }]
                        }]
                    } call
                },
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable other],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Tuple { Items: [Expr.Call bif, Expr.Variable forwarded] }, Expr.Variable remaining]
                    } retry
                }]
                || !DistinctBindings(key, value, arg) || !DistinctBindings(input, other)
                || key.Name != first.Name || field.Name != value.Name || last.Name != arg.Name
                || !IsImmediateBif(bif) || forwarded.Name != input.Name || remaining.Name != other.Name
                || retry.Function != function.Name || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            int otherwise = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                otherwise
            );
            EmitOwnedRecordHeap(7, 2);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTupleHeader(XRegisterTag, 4, 1);
            owner.LiteralOperand(prefix.Value);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 3);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitConstant(method.Value, 2);
            owner.EmitConstant(module.Value, 1);
            EmitPreparedTail(call, location);
            Mark(otherwise);
            EmitOwnedRecordHeap(3, 2);
            EmitNullaryValue(bif, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(retry, location);

            return true;
        }

        private bool TryEmitPairedAnnouncement(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [..,
                {
                    Guard: null, Patterns: [var head, Pattern.Variable reference, Pattern.Variable ownerId],
                    Body: Expr.Sequence sequence
                }] || sequence.Items is not [
                    Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable receiver,
                    Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call bif] }
                } send,
                    Expr.Call { Arguments: [Expr.Literal key, Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapped }, Expr.Variable input] }] } store,
                    Expr.Call { Arguments: [Expr.Variable parent] } observe, ..]
                || !IsImmediateBif(bif) || input.Name != reference.Name || parent.Name != ownerId.Name
                || !TryResolveOrdinaryCallTarget(store, out _) || !TryResolveOrdinaryCallTarget(observe, out _))
            {
                return false;
            }

            Atom? resultTag = null;
            Term? constant = null;
            Expr.Call finish;
            if (sequence.Items is [_, _, _, Expr.Call final, Expr.Literal done])
            {
                finish = final;
                constant = done.Value;
            }
            else if (sequence.Items is [_, _, _, Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Call last] }])
            {
                finish = last;
                resultTag = wrapper;
            }
            else
            {
                return false;
            }

            if (finish.Arguments is not [Expr.Variable destination] || destination.Name != receiver.Name
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            int empty = 0;
            if (function.Clauses.Count == 1 && head is Pattern.Variable direct
                && direct.Name == receiver.Name && DistinctBindings(direct, reference, ownerId))
            {
                EmitFrameAllocation(3, 3, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
            }
            else if (function.Clauses is [
            {
                Guard: null, Patterns: [var nil, var one, var two],
                Body: Expr.Call { Arguments: [Expr.Literal] } reject
            }, _]
                && IsEmptyListPattern(nil) && IsWildcard(one) && IsWildcard(two)
                && head is Pattern.List { Tail: null, Items: [Pattern.Tuple { Items: [var ignored, Pattern.Variable projected] }] }
                && IsWildcard(ignored) && projected.Name == receiver.Name && DistinctBindings(projected, reference, ownerId)
                && TryResolveOrdinaryCallTarget(reject, out _))
            {
                empty = Label();
                owner.EmitNonemptyList(0, empty);
                owner.Op(GetList, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 4);
                EmitTupleShapeTest(
                    XRegisterTag,
                    3,
                    2,
                    failure
                );
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 4);
                EmitFrameAllocation(4, 3, 3);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
            }
            else
            {
                return false;
            }

            EmitNullaryValue(bif, 0);
            EmitMessagePair(tag, XRegisterTag, 0);
            if (empty != 0)
            {
                SaveRequestField(3, 1, 0);
            }

            ReloadOutgoingY(empty == 0 ? 2 : 0, 0);
            EmitMessageSource(send, location);
            EmitOwnedRecordHeap(3, 0);
            int consumed = empty == 0 ? 1 : 2;
            EmitMessagePair(wrapped, YRegisterTag, consumed);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                consumed
            );
            TrimConsumedInput(2);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(store, new BeamSourceLocation(location.File, send.SourceLine));
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(1);
            at = EmitBranchCall(observe, at);
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(0);
            EmitBranchCall(finish, at);
            if (resultTag is not null)
            {
                EmitOwnedRecordHeap(3, 1);
                EmitResultWrapper(resultTag, XRegisterTag, 0);
            }
            else
            {
                owner.EmitConstant(constant!, 0);
            }

            owner.EmitFrameReturn();
            if (empty != 0)
            {
                Mark(empty);
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                var call = (Expr.Call)function.Clauses[0].Body;
                owner.EmitConstant(((Expr.Literal)call.Arguments[0]).Value, 0);
                EmitPreparedTail(call, location);
            }

            return true;
        }

        private bool TryEmitEntryConstructedSend(Clause clause, int functionInfo)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns:
                    [
                        Pattern.Tuple { Items: [Pattern.Variable field, Pattern.Variable receiver] },
                        Pattern.Variable input
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable destination } send, var result]
                    }
                }
                || receiver.Name != destination.Name
                || field.Name == receiver.Name || field.Name == input.Name || receiver.Name == input.Name
                || receiver.Name == VariableScopeNames.Wildcard
                || LocalFunctionEntries.Walk(send.Right).OfType<Expr.Variable>().Any(value => value.Name == receiver.Name)
                || !AttributeLiteral.TryNormalizeConstant(result, out Term continuation))
            {
                return false;
            }

            const int tupleRegister = 0;
            const int inputRegister = 1;
            const int fieldRegister = 2;
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal) { [receiver.Name] = tupleRegister };
            if (field.Name != VariableScopeNames.Wildcard)
            {
                inputs.Add(field.Name, fieldRegister);
            }

            if (input.Name != VariableScopeNames.Wildcard)
            {
                inputs.Add(input.Name, inputRegister);
            }

            if (ReadCallArgumentConstructions(
                [destination, send.Right],
                result: -1,
                saved: new Dictionary<string, int>(),
                inputs: inputs,
                preserveX0: true
            ) is not { } plan || plan.Live != fieldRegister + 1)
            {
                return false;
            }

            // The tuple lives in X0 until the message is ready. Only then replace it with the receiver.
            EmitTupleShapeTest(
                XRegisterTag,
                tupleRegister,
                2,
                functionInfo
            );
            EmitFrameAllocation(2, 0, plan.Constructions.Sum(item => item.HeapWords));
            owner.Op(GetTupleElement, XRegisterTag, tupleRegister);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, fieldRegister);
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            owner.EmitTupleElement(1, tupleRegister);
            var sendLocation = location;
            owner.EmitArithmeticLine(send.SourceLine, ref sendLocation);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(continuation, 0);
            owner.EmitFrameReturn();

            return true;
        }
    }
}
