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

        private bool TryEmitApplyChoices(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [
                        Pattern.Variable module, Pattern.Variable name, Pattern.Variable args]
                    }], Body: Expr.Call remote
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }],
                    Body: Expr.Call variadic
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable unary, Pattern.Variable input] }],
                    Body: Expr.Apply { Function: Expr.Variable target } one
                },
                {
                    Guard: null, Patterns: [Pattern.Variable zero],
                    Body: Expr.Apply { Function: Expr.Variable fallback, Arguments: [] } none
                }]
                || !DistinctBindings(module, name, args) || !DistinctBindings(head, tail)
                || !DistinctBindings(unary, input) || IsWildcard(zero)
                || !IsApplyBif(remote) || !MatchesVariables(
                    remote.Arguments,
                    module,
                    name,
                    args
                )
                || variadic.Function != AutoImportNames.Apply || !owner.ResolvesErlangBif(variadic)
                || !MatchesVariables(variadic.Arguments, head, tail)
                || target.Name != unary.Name || !MatchesVariables(one.Arguments, input) || fallback.Name != zero.Name)
            {
                return false;
            }

            // A list and a tuple are disjoint. One arity dispatch keeps the
            // original operand intact for every other term, including tuples
            // of an unhandled size, which are applied as zero-argument funs.
            int tuple = Label();
            int triple = Label();
            int pair = Label();
            int other = Label();
            owner.Op(IsNonemptyList, LabelTag, tuple);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitCallLine(variadic, location);
            EmitTerminalCallTail(
                variadic,
                ErlangModuleNames.Module,
                false,
                0
            );

            Mark(tuple);
            owner.Op(IsTuple, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(LabelTag, other);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, pair);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, triple);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(Swap, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.EmitCallLine(remote, CallLocation(variadic, location));
            EmitTerminalCallTail(
                remote,
                ErlangModuleNames.Module,
                false,
                0
            );

            Mark(pair);
            EmitFrameAllocation(1, 0);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitFunctionValueCallOpcode(one);
            owner.EmitFrameReturn();
            Mark(other);
            EmitFrameAllocation(1, 0);
            EmitFunctionValueCallOpcode(none);
            owner.EmitFrameReturn();

            return true;
        }

        private bool TryEmitCountedProjection(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                        Pattern.Tuple { Items: [Pattern.Variable counter, Pattern.Variable state] },
                        Pattern.Variable key, Pattern.Variable ignored, Pattern.Variable name, Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple
                            {
                                Items: [
                                Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable item] },
                                Pattern.Variable rest]
                            },
                            Value: Expr.Call { DynamicRemote: false } read
                        },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [
                                Expr.Binary
                            {
                                Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                                Left: Expr.Variable current, Right: Expr.Literal { Value: Integer step }
                            } advance, ..]
                        } resume]
                    }
                }]
                || !DistinctBindings(
                    counter,
                    state,
                    key,
                    name,
                    context,
                    item,
                    rest
                )
                || !IsWildcard(ignored) && !DistinctBindings(
                    counter,
                    state,
                    key,
                    name,
                    context,
                    item,
                    rest,
                    ignored
                )
                || !MatchesVariables(read.Arguments, state) || current.Name != counter.Name
                || !MatchesVariables(
                    resume.Arguments.Skip(1).ToArray(),
                    key,
                    item,
                    rest,
                    name,
                    context
                )
                || !entries.ContainsKey((resume.Function, resume.Arguments.Count)))
            {
                return false;
            }

            int failed = Label();
            const int frame = 4;
            EmitTupleArityGuard(0, 2, failure);
            EmitFrameAllocation(function.Arity, frame);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 1, 0);
            var at = EmitBranchCall(read, location);
            EmitTupleArityGuard(0, 2, failed);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                1,
                tag,
                2
            );

            // Arithmetic can fail, so keep it after both shape tests. The
            // projected fields themselves are now total and can be delayed.
            owner.EmitArithmeticLine(advance.SourceLine, ref at);
            EmitCheckedArithmetic(advance.Operator, 2);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitTuplePart(0, 1, 3);
            ReloadOutgoingY(1, 5);
            ReloadOutgoingY(2, 4);
            owner.MoveToX0(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(3, 1);
            EmitTerminalCallTail(
                resume,
                null,
                true,
                frame
            );
            Mark(failed);
            owner.EmitCallLine(read, at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private void EmitSavedPairTail(Expr.Call call, int frame, int? secondSlot = null)
        {
            EmitOwnedRecordHeap(3, secondSlot.HasValue ? 0 : 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, frame - 1);
            if (secondSlot.HasValue)
            {
                owner.Operand(YRegisterTag, secondSlot.Value);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            ReloadOutgoingY(secondSlot.HasValue ? 0 : 1, 2);
            ReloadOutgoingY(secondSlot.HasValue ? 1 : 0, 0);
            EmitTerminalCallTail(
                call,
                null,
                true,
                frame
            );
        }

        private bool TryEmitCountedKeyTransfer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                        Pattern.Variable count, Pattern.Variable key, Pattern.Tuple { Items: [Pattern.Variable same, var unused] },
                        Pattern.Variable rest, Pattern.Variable name, Pattern.Variable table],
                    Body: Expr.Call { DynamicRemote: false, Module: null } hit
                },
                {
                    Guard: null,
                    Patterns: [
                        Pattern.Variable total, Pattern.Variable sought, Pattern.Variable item, Pattern.Variable remaining,
                        Pattern.Variable index, Pattern.Variable context],
                    Body: Expr.Call
                    {
                        DynamicRemote: false, Module: null, Arguments: [
                            Expr.Variable field,
                            Expr.Tuple
                        {
                            Items: [
                                Expr.Variable counter,
                                Expr.Call
                            {
                                DynamicRemote: false, Module: null, Arguments: [
                                        Expr.Variable find,
                                        Expr.Call
                                {
                                    DynamicRemote: false, Arguments: [
                                                Expr.List { Tail: null, Items: [Expr.Variable element] }]
                                } seed,
                                        Expr.Variable tail]
                            } loop]
                        },
                            Expr.Variable map]
                    } write
                }]
                || !IsWildcard(unused) || !DistinctBindings(
                    count,
                    key,
                    rest,
                    name,
                    table
                )
                || !DistinctBindings(
                    total,
                    sought,
                    item,
                    remaining,
                    index,
                    context
                )
                || key.Name != same.Name || !MatchesVariables(
                    hit.Arguments,
                    count,
                    rest,
                    name,
                    table
                )
                || counter.Name != total.Name || find.Name != sought.Name || element.Name != item.Name
                || tail.Name != remaining.Name || field.Name != index.Name || map.Name != context.Name
                || !new[] { hit, loop, write }.All(call => entries.ContainsKey((call.Function, call.Arguments.Count))))
            {
                return false;
            }

            int miss = Label();
            EmitTupleArityGuard(2, 2, miss);
            owner.EmitTuplePart(2, 0, function.Arity);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, function.Arity);
            owner.Operand(XRegisterTag, 1);
            owner.EmitOrderedTailMoves([(1, 3), (2, 4), (3, 5)], []);
            EmitTerminalCallTail(
                hit,
                null,
                false,
                0
            );

            Mark(miss);
            const int frame = 5;
            EmitFrameAllocation(function.Arity, frame, 2);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            EmitFormatCons(
                XRegisterTag,
                2,
                null,
                0,
                0
            );
            var at = EmitBranchCall(seed, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, frame - 2);
            EmitBranchCall(loop, at);
            EmitSavedPairTail(write, frame - 2);

            return true;
        }

        private bool TryEmitCountedAlternatives(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Literal { Value: Integer boundary }, Pattern.Variable source,
                        Pattern.Variable name, Pattern.Variable map],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Literal expected, Value: Expr.Call { DynamicRemote: false } check },
                        Expr.Call { Module: null, DynamicRemote: false } remove]
                    }
                },
                {
                    Guard: null, Patterns: [
                        Pattern.Variable number, Pattern.Variable state, Pattern.Variable key, Pattern.Variable table],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { DynamicRemote: false, Arguments: [Expr.Call { DynamicRemote: false } read] } effect,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable index, Expr.Tuple pair, Expr.Variable context]
                        } write]
                    }
                }]
                || !DistinctBindings(source, name, map) || !DistinctBindings(
                    number,
                    state,
                    key,
                    table
                )
                || !MatchesVariables(check.Arguments, source) || !MatchesVariables(remove.Arguments, name, map)
                || !MatchesVariables(read.Arguments, state) || !MatchesVariables(pair.Items, number, state)
                || index.Name != key.Name || context.Name != table.Name
                || !entries.ContainsKey((remove.Function, remove.Arguments.Count))
                || !entries.ContainsKey((write.Function, write.Arguments.Count)))
            {
                return false;
            }

            bool numeric = AllPrivateArguments(
                function,
                0,
                argument => argument is Expr.Literal { Value: Integer or FloatTerm }
                    or Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus }
            );
            int more = Label();
            int invalid = Label();
            owner.Op(ExactEqualTest, LabelTag, more);
            if (numeric)
            {
                owner.EmitTypedRegister(0, NumberTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.LiteralOperand(boundary);
            EmitFrameAllocation(function.Arity, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(check, location);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitTerminalCallTail(
                remove,
                null,
                true,
                2
            );

            Mark(more);
            EmitFrameAllocation(function.Arity, function.Arity);
            for (int i = function.Arity - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, function.Arity - 1 - i);
            }

            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(read, location);
            at = EmitBranchCall(effect, at);
            EmitSavedPairTail(write, function.Arity, 2);
            Mark(invalid);
            owner.EmitCallLine(check, at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private static bool ReadAtomBinding(Erlang.Pattern pattern, out Erlang.Pattern.Variable name, out Atom value)
        {
            name = null!;
            value = null!;
            if (pattern is not AliasPattern alias || !TryReadPatternAlias(alias, out name, out var shape)
                || IsWildcard(name) || shape is not Erlang.Pattern.Literal { Value: Atom atom })
                return false;

            value = atom;

            return true;
        }

        private bool TryEmitProjectedPairResult(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [AliasPattern pair], Body: Expr.Variable result },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var key, Erlang.Pattern.Variable field] }],
                    Body: Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.Variable arg, Expr.Literal constant] } effect, Expr.Variable returned] }
                }]
                || !TryReadPatternAlias(pair, out var original, out var shape) || IsWildcard(original)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom pass }, var ignored] }
                || !IsWildcard(ignored) || original.Name != result.Name || !ReadAtomBinding(key, out var name, out var action)
                || !DistinctBindings(name, field) || field.Name != arg.Name || name.Name != returned.Name || pass.Name == action.Name
                || !TryResolveOrdinaryCallTarget(effect, out _)
                || !AllPrivateArguments(function, 0, value => value is Expr.Tuple { Items.Count: 2 } or Expr.Literal { Value: TupleTerm { Items.Count: 2 } }))
                return false;

            int first = Label();
            int last = Label();
            bool descending = MapKeyOrder.Compare(action, pass) > 0;
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitMembershipSelect(1, failure, descending ? [((Term)pass, last), (action, first)] : [((Term)action, last), (pass, first)]);
            Mark(first);
            if (!descending)
            {
                owner.instructions.WriteByte(Return);
                Mark(last);
            }

            EmitFrameAllocation(1, 0);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitConstant(constant.Value, 1);
            EmitBranchCall(effect, location);
            owner.EmitConstant(action, 0);
            owner.EmitFrameReturn();
            if (descending)
            {
                Mark(last);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool TryEmitCountedClosureWalk(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var ignored, Erlang.Pattern.Literal { Value: Integer stop }, var rest], Body: Expr.Literal done },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable count, Erlang.Pattern.Variable cursor],
                    Body: Expr.Sequence
                    {
                        Items: [
                          Expr.Apply { Function: Expr.Variable apply, Arguments: [Expr.Call read] },
                          Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable forwarded,
                              Expr.Binary
                            {
                                Operator: ErlangOperators.Minus or ErlangOperators.Plus, Left: Expr.Variable input,
                                Right: Expr.Literal { Value: Integer step }
                            } advance, Expr.Call next]
                        } recur]
                    }
                }]
                || !IsWildcard(ignored) || !IsWildcard(rest) || !DistinctBindings(callback, count, cursor)
                || apply.Name != callback.Name || forwarded.Name != callback.Name || input.Name != count.Name
                || recur.Function != function.Name || !entries.ContainsKey((function.Name, 3))
                || !MatchesVariables(read.Arguments, cursor) || !MatchesVariables(next.Arguments, cursor)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(next, out _)
                || !AllPrivateArguments(
                    function,
                    1,
                    expr => expr is Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus }
                    or Expr.Literal { Value: Integer or FloatTerm }
                ))
                return false;

            Expr.Fun? source = null;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, edge) =>
                {
                    if (ReferenceEquals(edge, recur))
                        return true;

                    if (edge.Arguments[0] is not Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 1 }] } closure
                        || source is not null && !ReferenceEquals(source, closure)
                        || !caller.Clauses.Any(row => HasUnshadowedInvocation(row, edge)))
                        return false;

                    source = closure;

                    return true;
                }
            ) || source is null)
                return false;

            var targets = owner.closures.Where(c => ReferenceEquals(c.SourceLambda, source)).ToArray();
            if (targets is not [{ Arity: 1, CaptureCount: 0 } target] || entries.ContainsKey((target.Name, 1)))
                return false;

            int loop = Label();
            owner.Op(ExactEqualTest, LabelTag, loop);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.LiteralOperand(stop);
            owner.EmitLiteralReturn(done.Value);
            Mark(loop);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(read, location);
            owner.EmitFieldCall(1, owner.DeferListClosureTarget(target.Name));
            owner.EmitArithmeticLine(advance.SourceLine, ref at);
            EmitCheckedArithmetic(advance.Operator, 0);
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(step);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            EmitBranchCall(next, at);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(1, 0);
            EmitTerminalCallTail(
                recur,
                null,
                true,
                2
            );

            return true;
        }

        private sealed record CountedUpdate(
            Expr.RecordUpdate Record,
            Expr.Binary Advance,
            Integer Step,
            int Counter,
            int First,
            int Second
        );

        private static CountedUpdate? ReadCountedUpdate(
            AliasPattern state,
            Expr.RecordUpdate write,
            Expr.Variable left,
            Expr.Variable right,
            HashSet<string> bound
        )
        {
            if (write is not
                {
                    Value: Expr.Variable baseValue, Fields: [
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                            Left: Expr.Variable counter, Right: Expr.Literal { Value: Integer step }
                        } change
                    }, _, _]
                }
                || !TryReadPatternAlias(state, out var name, out var pattern)
                || baseValue.Name != name.Name || !BindOnce(bound, name)
                || pattern is not Erlang.Pattern.Tuple tuple || tuple.Items.Count != write.Arity
                || ReadFreshRecordFields(tuple, bound, out var tag) is not { } fields || tag.Name != write.Name
                || !fields.TryGetValue(counter.Name, out int count) || !fields.TryGetValue(left.Name, out int first)
                || !fields.TryGetValue(right.Name, out int second) || count >= first || first >= second
                || write.Fields[0].Index != count || write.Fields[1].Index != first || write.Fields[2].Index != second)
                return null;

            return new(
                write,
                change,
                step,
                count,
                first,
                second
            );
        }

        private void EmitCountedUpdate(
            CountedUpdate plan,
            int state,
            int count,
            int first,
            Term? wrapper = null
        )
        {
            EmitOwnedRecordHeap(plan.Record.Arity + 1 + (wrapper is null ? 0 : 3), 1);
            EmitStackRecordUpdate(
                plan.Record.Arity,
                state,
                false,
                (plan.Counter, YRegisterTag, count, NumberTypeBits),
                (plan.First, YRegisterTag, first, 0),
                (plan.Second, XRegisterTag, 0, 0)
            );
            if (wrapper is not null)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.LiteralOperand(wrapper);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitFrameReturn(3);
        }

        private void EmitCounterStep(
            CountedUpdate plan,
            int state,
            int live,
            int slot,
            ref BeamSourceLocation at
        )
        {
            EmitSavedRecordField(state, plan.Counter, live - 1);
            owner.EmitArithmeticLine(plan.Advance.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Advance.Operator, live);
            owner.Operand(XRegisterTag, live - 1);
            owner.LiteralOperand(plan.Step);
            owner.Operand(YRegisterTag, slot);
        }

        private bool TryEmitCountedEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable key,
                            Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable target, Erlang.Pattern.Variable data]
                    },
                        AliasPattern state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable sender] },
                            Value: Expr.Call { Arguments: [Expr.Variable id, Expr.Variable table] } fetch
                        },
                        Expr.Call { Arguments: [Expr.Variable who, Expr.Call prepare] } send,
                        Expr.RecordUpdate
                        {
                            Fields: [_, { Value: Expr.Call { Arguments: [Expr.Variable removed, Expr.Variable source] } erase },
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Call { Arguments: [Expr.Variable lookup, Expr.Variable second] } read,
                                Expr.Variable pid, Expr.Variable info, Expr.Variable kept, Expr.Variable repeated]
                                } apply
                            }]
                        } write]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable eventValue, Erlang.Pattern.Variable current],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Literal reason, Expr.Tuple
                            {
                                Items: [
                        Expr.Literal context, Expr.Literal operation, Expr.List { Tail: null } list]
                            }]
                        } report, Expr.Variable result]
                    }
                }]
                || !DistinctBindings(
                    key,
                    target,
                    data,
                    name,
                    sender
                ) || !DistinctBindings(eventValue, current)
                || !MatchesVariables(list.Items, eventValue) || result.Name != current.Name
                || key.Name != id.Name || removed.Name != key.Name || table.Name != source.Name || sender.Name != who.Name
                || !MatchesVariables(prepare.Arguments, data) || lookup.Name != name.Name || pid.Name != target.Name
                || info.Name != data.Name || kept.Name != name.Name || repeated.Name != second.Name
                || ReadCountedUpdate(
                    state,
                    write,
                    source,
                    second,
                    [key.Name, target.Name, data.Name, name.Name, sender.Name]
                ) is not { } plan
                || new[] { fetch, prepare, send, erase, read, apply, report }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int other = Label();
            int bad = Label();
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                0,
                tag,
                5
            );
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitAtomTest(2, kind.Name, other);
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                1,
                Term.A(write.Name),
                write.Arity
            );
            EmitFrameAllocation(2, 7);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(1, 5);
            SaveOutgoingX(0, 6);
            SaveRequestField(1, plan.First, 4);
            SaveRequestField(0, 1, 3);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(3, 0);
            var failure = EmitBranchCall(fetch, location);
            SaveOutgoingX(0, 2);
            EmitTupleArityGuard(0, 2, bad);
            SaveRequestField(0, 0, 1);
            EmitSavedStateField(6, 4, 0);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(prepare, failure);
            EmitSavedRecordField(2, 1, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitFrameInitialization(2, 3);
            at = EmitBranchCall(send, at);
            EmitCounterStep(
                plan,
                5,
                1,
                2,
                ref at
            );
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(3, 0);
            EmitFrameInitialization(3, 5);
            at = EmitBranchCall(erase, at);
            EmitSavedStateField(5, plan.Second, 4);
            ReloadOutgoingY(1, 2);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(4, 1);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(read, at);
            EmitSavedRecordField(6, 3, 1);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(4, 4);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                6
            );
            owner.MoveRegister(
                YRegisterTag,
                3,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 3);
            EmitBranchCall(apply, at);
            EmitCountedUpdate(
                plan,
                1,
                2,
                0
            );

            Mark(other);
            EmitDispatchReport(
                reason,
                context,
                operation,
                report,
                true
            );
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            EmitRegisterTupleMatchFailures([(bad, failure)]);

            return true;
        }

        private bool TryEmitGuardedCountedUpdate(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } },
                        _, _, _, _, _, Erlang.Pattern.Variable unchanged] rejected,
                    Body: Expr.Tuple { Items: [Expr.Literal response, Expr.Literal reason, Expr.Variable returned] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                        Erlang.Pattern.Variable input, Erlang.Pattern.Variable peer, Erlang.Pattern.Variable key,
                        Erlang.Pattern.Variable payload, Erlang.Pattern.Variable limit, AliasPattern state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable reference,
                            Value: Expr.Call { Function: AutoImportNames.MakeRef, Arguments: [] } fresh
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable worker, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable token, Expr.Variable body, Expr.Call prepare]
                            } start
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable monitor, Value: Expr.Call
                            {
                                Function: AutoImportNames.Monitor, Arguments: [Expr.Literal kind, Expr.Variable pid]
                            } watch
                        },
                        Expr.Tuple
                        {
                            Items: [Expr.Literal wrapper, Expr.RecordUpdate
                            {
                                Fields: [_,
                                {
                                    Value: Expr.Call
                                    {
                                        Arguments: [Expr.Variable id, Expr.Tuple { Items: [Expr.Variable name, Expr.Call convert] },
                                Expr.Variable left]
                                    } store
                                },
                                {
                                    Value: Expr.Call
                                    {
                                        Arguments: [Expr.Variable again,
                                Expr.Call { Arguments: [Expr.Variable item, Expr.Tuple pair] } combine, Expr.Variable right]
                                    } save
                                }
                        ]
                            } write]
                        }]
                    }
                }]
                || IsWildcard(unchanged) || returned.Name != unchanged.Name
                || rejected.Skip(1).SkipLast(1).Any(p => p is not Erlang.Pattern.Variable and not Erlang.Pattern.Any)
                || !DistinctBindings([unchanged, .. rejected.Skip(1).SkipLast(1).Where(p => !IsWildcard(p)).Cast<Erlang.Pattern.Variable>()])
                || !DistinctBindings(
                    input,
                    peer,
                    key,
                    payload,
                    limit,
                    reference,
                    worker,
                    monitor
                )
                || !MatchesVariables(prepare.Arguments, limit, input) || token.Name != reference.Name || payload.Name != body.Name
                || pid.Name != worker.Name || monitor.Name != id.Name || key.Name != name.Name || key.Name != again.Name
                || !MatchesVariables(convert.Arguments, peer) || item.Name != input.Name || !MatchesVariables(pair.Items, worker, reference)
                || !owner.ResolvesErlangBif(fresh) || !owner.ResolvesErlangBif(watch)
                || new[] { prepare, start, convert, store, combine, save }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || ReadCountedUpdate(
                    state,
                    write,
                    left,
                    right,
                    [input.Name, peer.Name, key.Name, payload.Name, limit.Name, reference.Name, worker.Name, monitor.Name]
                ) is not { } plan
                || !AllPrivateArguments(
                    function,
                    0,
                    expr => expr is Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual
                    or ErlangOperators.Less or ErlangOperators.Greater
                    } or Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } }
                )
                || !HasProvenRecordInput(
                    function,
                    6,
                    write.Name,
                    write.Arity
                ))
                return false;

            int other = Label();
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, other);
            EmitFrameAllocation(7, 7);
            EmitFrameInitialization(0, 1);
            for (int i = 6; i > 0; i--)
                SaveOutgoingX(i, 7 - i);

            Call(ErlangModuleNames.Module, fresh.Function, 0);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(6, 1);
            var at = EmitBranchCall(prepare, location);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            EmitFrameInitialization(3, 4);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(start, at);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(kind.Value, 0);
            at = EmitBranchCall(watch, at);
            EmitCounterStep(
                plan,
                1,
                2,
                0,
                ref at
            );
            owner.Op(Swap, YRegisterTag, 5);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(convert, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            EmitSavedRecordField(1, plan.First, 2);
            ReloadOutgoingY(5, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                5
            );
            EmitRangeTrim(1, 6);
            at = EmitBranchCall(store, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Op(Swap, YRegisterTag, 5);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 4);
            at = EmitBranchCall(combine, at);
            EmitSavedRecordField(0, plan.Second, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 3);
            EmitBranchCall(save, at);
            EmitCountedUpdate(
                plan,
                0,
                1,
                2,
                wrapper.Value
            );
            Mark(other);
            EmitOwnedRecordHeap(4, 7);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(response.Value);
            owner.LiteralOperand(reason.Value);
            owner.Operand(XRegisterTag, 6);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool HasCapturedReference(FunctionDefinition function, int column)
        {
            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (call.Arguments[column] is not Expr.Variable variable || caller.Clauses is not [{ Body: Expr.Call outer } row]
                    || outer.Arguments is not [Expr.Fun { SelfName: null, Clauses: [{ Patterns: [], Guard: null, Body: Expr.Call nested }] }]
                    || !(ReferenceEquals(nested, call) || nested.Arguments is [var value] && ReferenceEquals(value, call)))
                    return false;

                for (int i = 0; i < row.Patterns.Count; i++)
                {
                    if (row.Patterns[i] is Erlang.Pattern.Variable parameter && parameter.Name == variable.Name)
                        return AllPrivateSources(caller, i, producer => producer is { Function: AutoImportNames.MakeRef, Arguments: [] }
                            && owner.ResolvesErlangBif(producer));
                }

                return false;
            }
            );
        }

        private bool TryEmitCorrelatedMonitorBranches(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable token, Erlang.Pattern.Variable input, Erlang.Pattern.Variable limit],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable timer, Value: Expr.Call prepare },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable reference, Value: Expr.Call
                            {
                                Function: AutoImportNames.Monitor, Arguments: [Expr.Literal kind, Expr.Literal subject]
                            } watch
                        },
                    Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable id, Erlang.Pattern.Literal { Value: Atom good }] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Call cancel,
                                Expr.Call { Function: AutoImportNames.Demonitor, Arguments: [Expr.Variable released, var options] } close,
                                Expr.Tuple { Items: [Expr.Literal result, Expr.Call compute] }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable other, var code] }],
                                Body: Expr.Variable returned
                            },
                            { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable message }
                    ]
                        }]
                    }
                }]
                || !ReadAtomBinding(code, out var status, out var expired) || good.Name == expired.Name || status.Name != returned.Name
                || !TryReadPatternAlias(alias, out var whole, out var shape) || message.Name != whole.Name
                || shape is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable correlated,
                    Erlang.Pattern.Literal { Value: Atom what }, ..] fields
                }
                || fields.Skip(3).Any(p => p is not Erlang.Pattern.Variable and not Erlang.Pattern.Any)
                || !DistinctBindings(
                    token,
                    input,
                    limit,
                    timer,
                    reference,
                    status
                )
                || !DistinctBindings([token, input, limit, timer, reference, whole, .. fields.Skip(3).Where(p => !IsWildcard(p)).Cast<Erlang.Pattern.Variable>()])
                || correlated.Name != reference.Name || released.Name != reference.Name || id.Name != token.Name || other.Name != token.Name
                || !MatchesVariables(prepare.Arguments, token, limit) || !MatchesVariables(cancel.Arguments, timer)
                || !MatchesVariables(compute.Arguments, input) || !owner.ResolvesErlangBif(watch) || !owner.ResolvesErlangBif(close)
                || !TryFoldSourceConstant(options, out var flags) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(cancel, out _) || !TryResolveOrdinaryCallTarget(compute, out _))
                return false;

            bool typed = AllPrivateSources(function, 0, call => call is { Function: AutoImportNames.MakeRef, Arguments: [] }
                && owner.ResolvesErlangBif(call)) || HasCapturedReference(function, 0);
            EmitFrameAllocation(3, 5);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(prepare, location);
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 2);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(subject.Value, 1);
            owner.EmitConstant(kind.Value, 0);
            at = EmitBranchCall(watch, at);
            SaveOutgoingX(0, 0);
            owner.Op(ReceiveMarkerBind, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);

            // A reply tagged with the original token can precede monitor/2.
            // Only its own notification is known to follow the marker.
            int loop = Label();
            int down = Label();
            int pair = Label();
            int first = Label();
            int last = Label();
            int retry = Label();
            int wait = Label();
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(retry, [(2, pair), (fields.Count, down)]);
            Mark(down);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 3);
            owner.EmitAtomTest(1, tag.Name, retry);
            owner.EmitAtomTest(3, what.Name, retry);
            EmitReceiveCompare(
                2,
                0,
                retry,
                true
            );
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(5);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            bool expireFirst = MapKeyOrder.Compare(expired, good) > 0;
            owner.EmitMembershipSelect(0, retry, expireFirst ? [((Term)good, last), (expired, first)] : [((Term)expired, last), (good, first)]);
            Mark(first);
            if (expireFirst)
            {
                EmitExpiry();
                Mark(last);
            }

            EmitReceiveCompare(
                1,
                4,
                retry,
                typed
            );
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            EmitRangeTrim(3, 2);
            at = EmitBranchCall(cancel, at);
            owner.EmitConstant(flags, 1);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(close, at);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(compute, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(result.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();
            if (!expireFirst)
            {
                Mark(last);
                EmitExpiry();
            }

            EmitWaitEdges(loop, retry, wait);

            return true;

            void EmitExpiry()
            {
                EmitReceiveCompare(
                    1,
                    4,
                    retry,
                    typed
                );
                owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(expired, 0);
                owner.EmitFrameReturn(5);
            }
        }

        private bool TryEmitDeferredTransfers(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitProjectedPairResult(function, failure) || TryEmitDeferredPair(function) || TryEmitApplyChoices(function),
                2 => TryEmitCountedEffect(function) || TryEmitProjectedDispatch(function, failure) || TryEmitDeferredPair(function) || TryEmitBoundTimeout(function),
                3 => TryEmitCorrelatedMonitorBranches(function) || TryEmitCountedClosureWalk(function) || TryEmitCheckedPairTransfer(function),
                7 => TryEmitGuardedCountedUpdate(function),
                4 => TryEmitRepeatedKeyTransfer(function) || TryEmitCountedAlternatives(function),
                5 => TryEmitCountedProjection(function, failure),
                6 => TryEmitCountedKeyTransfer(function),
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
