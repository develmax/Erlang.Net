using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private HashSet<Atom>? ReadReplyTags(Expr? root, FunctionDefinition? entry = null, int parameter = 0)
        {
            var results = new HashSet<(string Name, int Arity)>();
            var inputs = new HashSet<(string Name, int Arity, int Index)>();
            var tags = new HashSet<Atom>();
            bool proven = entry is not null ? Input(entry, parameter) : root is not null && Normal(root);

            return proven && tags.Count != 0 ? tags : null;

            bool Input(FunctionDefinition target, int index)
            {
                if (!inputs.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(target, target.Arity, (_, call) => Normal(call.Arguments[index]));
            }

            bool Normal(Expr body)
            {
                switch (body)
                {
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, _] }:
                        tags.Add(label);

                        return true;
                    case Expr.Literal { Value: TupleTerm { Items: [Atom tag, _] } }:
                        tags.Add(tag);

                        return true;
                    case Expr.Sequence { Items: [.., var last] }:
                        return Normal(last);
                    case Expr.Case choice:
                        return choice.Clauses.Count > 0 && choice.Clauses.All(row => Normal(row.Body));
                    case Expr.Receive { Timeout: null, After: null } receive:
                        return receive.Clauses.Count > 0 && receive.Clauses.All(row => Normal(row.Body));
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var signature = (call.Function, call.Arguments.Count);
                        if (!localFunctions.TryGetValue(signature, out var target) || target.IsInlineFailure
                            || owner.IsDeclaredNative(signature) || target.Clauses.Count == 0)
                        {
                            return false;
                        }

                        return !results.Add(signature) || target.Clauses.All(row =>
                        {
                            if (row.Body is not Expr.Variable saved)
                            {
                                return Normal(row.Body);
                            }

                            // Directly returning an argument or its whole alias
                            // preserves exactly the domain of its callers.
                            for (int i = 0; i < row.Patterns.Count; i++)
                            {
                                if (row.Patterns[i] is Erlang.Pattern.Variable value && value.Name == saved.Name
                                    || row.Patterns[i] is AliasPattern alias && TryReadPatternAlias(alias, out var bound, out _)
                                        && bound.Name == saved.Name)
                                {
                                    return Input(target, i);
                                }
                            }

                            return false;
                        });
                    default:
                        return false;
                }
            }
        }

        private static bool IsFreshReplyRow(IReadOnlyList<Erlang.Pattern> cells)
        {
            var bindings = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in cells)
            {
                if (!IsEffectWildcard(item) && (item is not Erlang.Pattern.Variable variable || !BindOnce(bindings, variable)))
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryEmitReplySequence(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [var x], Tail: { } xs }, AliasPattern alias, var unused
                    ], Body: Expr.Variable early
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, var previous] },
                        Erlang.Pattern.Variable context
                    ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest, Expr.Call request, Expr.Variable retained]
                    } loop
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [var skipHead], Tail: { } skipTail }, Erlang.Pattern.Variable skipped, var skipContext
                    ], Body: Expr.Variable forwarded
                },
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable result, var ignored], Body: Expr.Variable last
                }
            ] || !TryReadPatternAlias(alias, out var value, out var shape) || shape is not Erlang.Pattern.Tuple
            {
                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom error }, var reason] }]
            } || !tag.Equals(success) || !IsFreshReplyRow([x, xs, value, reason, unused]) || early.Name != value.Name
                || !IsFreshReplyRow([head, tail, previous, context]) || !DistinctBindings(head, tail, context)
                || !MatchesVariables(request.Arguments, head, context) || !TryResolveOrdinaryCallTarget(request, out var module)
                || loop.Function != function.Name || rest.Name != tail.Name || retained.Name != context.Name
                || !IsFreshReplyRow([skipHead, skipTail, skipped, skipContext]) || skipped.Name != forwarded.Name
                || !IsEmptyListPattern(nil) || !IsFreshReplyRow([result, ignored]) || result.Name != last.Name)
            {
                return false;
            }

            bool pair = ReadReplyTags(null, function, 1) is not null;
            int info = owner.nextLabel - 2;
            int step = Label();
            int empty = Label();
            int done = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            if (pair)
            {
                owner.Op(IsTaggedTuple, LabelTag, done);
                owner.EmitTypedRegister(1, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(success);
            }
            else
            {
                owner.EmitRecordTest(
                    done,
                    XRegisterTag,
                    1,
                    success,
                    2
                );
            }
            owner.EmitTuplePart(1, 1, 4);
            owner.EmitRecordTest(
                step,
                XRegisterTag,
                4,
                error,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(step);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(request with { Module = module }, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                loop,
                null,
                [],
                []
            ), at, 2);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, info);
            Mark(done);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitReportingReceive(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state], Body: Expr.Receive
                    {
                        Timeout: null, After: null,
                        Clauses: [
                        {
                            Patterns: [AliasPattern alias], Guard: Expr.Call check,
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Call
                                {
                                    Arguments: [
                                        Expr.Variable request, Expr.Call
                                    {
                                        DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal key]
                                    } lookup, Expr.Literal suffix
                                    ]
                                } log,
                                    Expr.Case
                                {
                                    Value: Expr.Call query,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom halt }, Erlang.Pattern.Variable reason]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [
                                                    Expr.Call
                                            {
                                                Arguments: [
                                                        Expr.Variable destination, Expr.Variable marker, Expr.Tuple
                                                {
                                                    Items: [Expr.Literal fault, Expr.Variable detail]
                                                }
                                                    ]
                                            } reject,
                                                    Expr.Literal finished
                                                ]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable reply]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [
                                                    Expr.Call respond, Expr.Call { Module: null, DynamicRemote: false } next
                                                ]
                                        }
                                    }
                                        ]
                                }
                                ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable ignored],
                            Body: Expr.Call { Module: null, DynamicRemote: false } repeat
                        }
                        ]
                    }
                }
            ] || !TryReadPatternAlias(alias, out var message, out var pattern) || pattern is not Erlang.Pattern.Tuple
            {
                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable sender,
                        Erlang.Pattern.Variable token, Erlang.Pattern.Variable input]
            } || !DistinctBindings(
                state,
                message,
                sender,
                token,
                input,
                reason
            )
                || !DistinctBindings(
                    state,
                    message,
                    sender,
                    token,
                    input,
                    reply
                ) || ignored.Name == state.Name
                || !IsDirectStateBif(check, AutoImportNames.IsPid, sender.Name) || message.Name != request.Name
                || !owner.ResolvesErlangBif(lookup) || !TryResolveOrdinaryCallTarget(log, out var write)
                || !MatchesVariables(query.Arguments, input, state) || !TryResolveOrdinaryCallTarget(query, out var invoke)
                || halt.Equals(ok) || ReadReplyTags(query) is not { } tags || !tags.SetEquals([halt, ok])
                || destination.Name != sender.Name || token.Name != marker.Name || detail.Name != reason.Name
                || !TryResolveOrdinaryCallTarget(reject, out var failed)
                || !MatchesVariables(
                    respond.Arguments,
                    sender,
                    token,
                    reply
                ) || !TryResolveOrdinaryCallTarget(respond, out var answer)
                || !MatchesVariables(next.Arguments, state) || !MatchesVariables(repeat.Arguments, state)
                || next.Function != function.Name || repeat.Function != function.Name)
            {
                return false;
            }

            int scan = Label();
            int success = Label();
            int other = Label();
            int wait = Label();
            EmitBranchFrame(1, 2);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                0,
                tag,
                4
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsPid, LabelTag, other);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitDictionaryLookup(1, key.Value);
            owner.EmitConstant(suffix.Value, 2);
            var at = EmitBranchCall(log with { Module = write }, location);
            EmitSavedRecordField(1, 3, 0);
            ReloadOutgoingY(2, 1);
            at = EmitBranchCall(query with { Module = invoke }, at);
            EmitSavedRecordField(1, 2, 1);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(2, halt.Name, success);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 2);
            owner.LiteralOperand(fault.Value);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(3, 0);
            EmitBranchCall(reject with { Module = failed }, at);
            owner.EmitConstant(finished.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(success);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(respond with { Module = answer }, at);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), at, 1);
            Mark(other);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(2, 0);
            EmitPreparedFrameTail(new EntryCall(
                repeat,
                null,
                [],
                []
            ), at, 3);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }
    }
}
