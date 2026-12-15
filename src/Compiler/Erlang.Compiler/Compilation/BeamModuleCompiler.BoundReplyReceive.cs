using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DeferredPairPlan(Atom Bypass, Term Label, Expr.Call Schedule);

        private static Atom? ReadAtomIdentity(Pattern pattern, Expr body)
        {
            if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var name, out var shape)
                && shape is Pattern.Literal { Value: Atom value } && !IsWildcard(name)
                && body is Expr.Variable result && result.Name == name.Name)
            {
                return value;
            }

            return pattern is Pattern.Literal { Value: Atom key } && body is Expr.Literal same && same.Value.Equals(key) ? key : null;
        }

        private DeferredPairPlan? ReadDeferredPair(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Variable unused, var bypass], Body: var unchanged },
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable duration],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable message,
                            Value: Expr.Tuple { Items: [Expr.Variable content, Expr.Literal label] }
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable token, Value: Expr.Call
                            {
                                DynamicRemote: false,
                                Arguments: [Expr.Variable time, Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self,
                                    Expr.Variable sent]
                            } schedule
                        },
                        Expr.Tuple { Items: [Expr.Variable returned, Expr.Variable saved] }]
                    }
                }]
                || ReadAtomIdentity(bypass, unchanged) is not { } sentinel
                || unchanged is Expr.Variable same && unused.Name == same.Name
                || !DistinctBindings(
                    input,
                    duration,
                    message,
                    token
                )
                || input.Name != content.Name || duration.Name != time.Name || message.Name != sent.Name
                || token.Name != returned.Name || message.Name != saved.Name || !owner.ResolvesErlangBif(self)
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return null;
            }

            return new(sentinel, label.Value, schedule);
        }

        private Expr.Call? ReadDeferredConsumer(FunctionDefinition function, out Expr.Call effect)
        {
            effect = null!;
            if (function.Clauses is not [
                { Guard: null, Patterns: [var bypass], Body: var unchanged },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] }],
                    Body: Expr.Call
                    {
                        DynamicRemote: false, Module: null,
                        Arguments: [Expr.Variable saved, Expr.Call { DynamicRemote: false } invoke]
                    } resume
                }]
                || ReadAtomIdentity(bypass, unchanged) is not { } sentinel || !DistinctBindings(first, second)
                || !MatchesVariables(invoke.Arguments, first) || saved.Name != second.Name
                || !entries.ContainsKey((resume.Function, resume.Arguments.Count))
                || !AllPrivateSources(
                    function,
                    0,
                    call => call is { Module: null, DynamicRemote: false }
                    && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var producer)
                    && ReadDeferredPair(producer) is { } plan && plan.Bypass.Equals(sentinel)
                ))
            {
                return null;
            }

            effect = invoke;

            return resume;
        }

        private bool TryEmitDeferredPair(FunctionDefinition function)
        {
            if (function.Arity == 2 && ReadDeferredPair(function) is { } plan)
            {
                int create = Label();
                owner.EmitAtomTest(1, plan.Bypass.Name, create);
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
                Mark(create);
                EmitFrameAllocation(2, 1, 3);
                owner.EmitTupleHeader(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(plan.Label);
                EmitReceiverSelf(0);
                ReloadOutgoingY(0, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCall(plan.Schedule, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (function.Arity == 1 && ReadDeferredConsumer(function, out var effect) is { } continuation)
            {
                int pass = Label();
                owner.Op(IsTuple, LabelTag, pass);
                owner.EmitTypedRegister(0, LocalAtomOrTupleType);
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitTuplePart(0, 0, 0);
                EmitBranchCall(effect, location);
                EmitSavedRecordField(0, 1, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitTerminalCallTail(
                    continuation,
                    null,
                    true,
                    1
                );
                Mark(pass);
                owner.instructions.WriteByte(Return);

                return true;
            }

            return false;
        }

        // In a matched receive the successful edge has already established the
        // result. A failing timeout match must preserve the timeout value and
        // its source line. Only the scanning edge needs a saved operand.
        private bool TryEmitBoundTimeout(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Literal { Value: Atom match }],
                    Body: Expr.Match
                    {
                        Pattern: Pattern.Literal expected,
                        Value: Expr.Receive
                        {
                            Clauses: [{ Guard: null, Patterns: [Pattern.Variable checkedValue], Body: Expr.Literal result }],
                            Timeout: Expr.Literal { Value: Integer timeout }, After: Expr.Literal expired
                        }
                    } assertion
                },
                { Guard: null, Patterns: [var ignored, var flag], Body: Expr.Literal fallback }]
                || IsWildcard(input) || input.Name != checkedValue.Name || !IsWildcard(ignored) || !IsWildcard(flag)
                || !expected.Value.Equals(result.Value) || expected.Value.Equals(expired.Value)
                || timeout.Value <= 0 || timeout.Value > uint.MaxValue)
            {
                return false;
            }

            bool knownTuple = HasOnlyLocalCalls(function, function.Arity,
                (caller, call) => ReferenceEquals(ReadDeferredConsumer(caller, out _), call));
            int scan = Label();
            int skip = Label();
            int wait = Label();
            int done = Label();
            owner.EmitAtomTest(1, match.Name, done);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            if (knownTuple)
            {
                owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, 0);
            }

            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.LiteralOperand(timeout);
            owner.instructions.WriteByte(ReceiveTimeout);
            var at = location;
            owner.EmitArithmeticLine(assertion.SourceLine, ref at);
            owner.instructions.WriteByte(BadMatch);
            owner.LiteralOperand(expired.Value);
            Mark(done);
            owner.EmitLiteralReturn(fallback.Value);

            return true;
        }

        private bool TryEmitProjectedDispatch(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable first] },
                        Pattern.Variable second],
                    Body: Expr.Call { Module: not null, DynamicRemote: false } tail
                },
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom alternative }, var ignored], Body: Expr.Literal other }]
                || !IsWildcard(ignored) || !DistinctBindings(first, second) || !MatchesVariables(tail.Arguments, first, second))
            {
                return false;
            }

            int atom = Label();
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitCallLine(tail, location);
            EmitTerminalCallTail(
                tail,
                tail.Module,
                false,
                0
            );
            Mark(atom);
            owner.EmitAtomTest(0, alternative.Name, failure);
            owner.EmitLiteralReturn(other.Value);

            return true;
        }

        // Project through the same register when the intermediate tuple has
        // one use. X0 must retain the complete result on both failure edges.
        private bool TryEmitCheckedPairTransfer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable prefix, Pattern.Variable source],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple
                            {
                                Items: [
                                Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] },
                                Pattern.Variable rest]
                            },
                            Value: Expr.Call { DynamicRemote: false } read
                        },
                        Expr.Call { Module: null, DynamicRemote: false } resume]
                    }
                }]
                || !DistinctBindings(
                    key,
                    prefix,
                    source,
                    value,
                    rest
                )
                || !MatchesVariables(read.Arguments, source) || !MatchesVariables(
                    resume.Arguments,
                    key,
                    value,
                    prefix,
                    rest
                )
                || !entries.ContainsKey((resume.Function, resume.Arguments.Count)))
            {
                return false;
            }

            int invalid = Label();
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(read, location);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                1,
                tag,
                2
            );
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitTuplePart(0, 1, 3);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 0);
            EmitTerminalCallTail(
                resume,
                null,
                true,
                2
            );
            Mark(invalid);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitRepeatedKeyTransfer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Variable key, Pattern.Tuple { Items: [Pattern.Variable same, var ignored] },
                        Pattern.Variable left, Pattern.Variable right],
                    Body: Expr.Call { Module: not null, DynamicRemote: false } accept
                },
                {
                    Guard: null, Patterns: [
                        Pattern.Variable saved, Pattern.Variable current, Pattern.Variable prefix, Pattern.Variable rest],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable original, Expr.Call { DynamicRemote: false } update, Expr.Variable suffix]
                    } resume
                }]
                || !IsWildcard(ignored) || !DistinctBindings(key, left, right) || key.Name != same.Name
                || !DistinctBindings(
                    saved,
                    current,
                    prefix,
                    rest
                )
                || !MatchesVariables(accept.Arguments, left, right) || !MatchesVariables(update.Arguments, current, prefix)
                || original.Name != saved.Name || suffix.Name != rest.Name
                || !entries.ContainsKey((resume.Function, resume.Arguments.Count)))
            {
                return false;
            }

            int next = Label();
            EmitTupleArityGuard(1, 2, next);
            owner.EmitTuplePart(1, 0, function.Arity);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, function.Arity);
            owner.Operand(XRegisterTag, 0);
            owner.EmitOrderedTailMoves([(0, 2), (1, 3)], []);
            owner.EmitCallLine(accept, location);
            EmitTerminalCallTail(
                accept,
                accept.Module,
                false,
                0
            );

            Mark(next);
            EmitFrameAllocation(function.Arity, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            owner.EmitOrderedTailMoves([(0, 1), (1, 2)], []);
            EmitBranchCall(update, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 0);
            EmitTerminalCallTail(
                resume,
                null,
                true,
                2
            );

            return true;
        }

        private bool TryEmitDeferredTransfers(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitDeferredPair(function),
                2 => TryEmitProjectedDispatch(function, failure) || TryEmitDeferredPair(function) || TryEmitBoundTimeout(function),
                3 => TryEmitCheckedPairTransfer(function),
                4 => TryEmitRepeatedKeyTransfer(function),
                _ => false
            };
        }

        private bool TryEmitBoundReplyReceive(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Pattern.Tuple { Items: [Pattern.Variable input, Pattern.Variable ignored] },
                    Pattern.Tuple { Items: [Pattern.Literal { Value: Atom recordTag }, ..] } record,
                    Pattern.Variable timeout
                ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: not null, DynamicRemote: false, Arguments: [
                        Expr.Variable listener, Expr.Call
                            {
                                Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                                Function: AutoImportNames.Self, Arguments: []
                            } self
                    ]
                        } accept,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                            Pattern.Literal { Value: Atom successTag }, Pattern.Variable sender
                        ]
                            }], Body: Expr.Receive
                            {
                                Timeout: null, After: null, Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [
                                Pattern.Variable expectedSender, Pattern.Literal { Value: Atom messageTag }, Pattern.Variable payload
                            ]
                                        }], Body: Expr.Tuple
                                        {
                                            Items: [
                                Expr.Literal { Value: Atom resultTag }, Expr.Variable received
                            ]
                                        }
                                    }
                        ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                            Pattern.Literal { Value: Atom errorTag }, Pattern.Variable reason
                        ]
                            }], Body: Expr.Tuple
                            {
                                Items: [
                            Expr.Literal { Value: Atom returnError }, Expr.Variable returnedReason
                        ]
                            }
                        }
                    ]
                    }
                }] || listener.Name != input.Name || expectedSender.Name != sender.Name || received.Name != payload.Name
                || returnedReason.Name != reason.Name || !errorTag.Equals(returnError) || successTag.Equals(errorTag)
                || !owner.ResolvesErlangBif(self) || owner.ResolvesErlangBif(accept)
                || !DistinctBindings(input, sender, payload) || !DistinctBindings(input, reason)
                || record.Items.Skip(1).Any(field => field is not Pattern.Variable { Name: VariableScopeNames.Wildcard })
                || new[] { ignored, timeout }.Any(variable => variable.Name != VariableScopeNames.Wildcard
                    && (variable.Name == input.Name || variable.Name == sender.Name
                        || variable.Name == payload.Name || variable.Name == reason.Name))
                || ignored.Name != VariableScopeNames.Wildcard && ignored.Name == timeout.Name)
            {
                return false;
            }

            int functionInfo = owner.nextLabel - 2;
            int success = Label();
            int scan = Label();
            int skip = Label();
            int wait = Label();
            int error = Label();
            int unmatched = Label();
            owner.EmitTupleCheck(0, 2, functionInfo);
            EmitDetailRecordTest(
                1,
                record.Items.Count,
                recordTag,
                functionInfo
            );
            owner.Op(Allocate, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.InitStackSlot(0);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(XRegisterTag, 1);
            owner.EmitTuplePart(0, 0, 0);
            var previous = location;
            EmitWindowCall(accept, ref previous);
            owner.EmitTupleCheck(0, 2, unmatched);
            owner.EmitTuplePart(0, 0, 1);
            if (TermOrder.Compare(errorTag, successTag, exact: true) < 0)
            {
                owner.EmitAtomSelection(
                    1,
                    unmatched,
                    errorTag.Name,
                    error,
                    successTag.Name,
                    success
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    1,
                    unmatched,
                    successTag.Name,
                    success,
                    errorTag.Name,
                    error
                );
            }

            Mark(success);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleCheck(0, 3, skip);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(messageTag);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(resultTag.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            Mark(error);
            owner.EmitFrameReturn(1);
            Mark(unmatched);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
