using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CommandInfo(
            Atom Signal,
            Atom Tag,
            Atom Category,
            Atom Field,
            Term Skip,
            EntryCall Effect,
            Term Result,
            Term Fallback
        );

        private sealed record CommandFinish(
            Expr.Match Read,
            Atom Key,
            EntryCall Effect,
            Atom Success,
            Expr.RecordAccess Access,
            Expr.Call Apply,
            Atom Method
        );

        private sealed class CommandArm(Atom? command, bool extra, ReplyProduct response)
        {
            internal Atom? Command { get; } = command;
            internal bool Extra { get; } = extra;
            internal ReplyProduct Reply { get; } = response;
            internal EntryCall? Update;
            internal Atom? Success;
            internal Term? Wrapper;
            internal ReplyProduct? Failure;
            internal CommandFinish? Finish;
            internal int Entry;
            internal int Shared;
            internal int Join;
            internal int More;
        }

        private static bool FreshCommandBindings(params Erlang.Pattern[] patterns)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);

            return patterns.All(pattern => IsEffectWildcard(pattern)
                || pattern is Erlang.Pattern.Variable variable && names.Add(variable.Name));
        }

        private CommandInfo? ReadCommandInfo(Clause signal, Clause fallback, Term defaultValue)
        {
            if (signal is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Literal { Value: Atom kind },
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable token,
                            Erlang.Pattern.Literal { Value: Atom category }, var ignored, Erlang.Pattern.Variable reason
                        ]
                    },
                        AliasPattern alias
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable first, Right: Expr.Literal except
                                },
                                Body: Expr.Call { Arguments: [Expr.Variable actual] } effect
                            },
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable second, Right: Expr.Literal skip
                                },
                                Body: Expr.Literal
                            }
                        ]
                        },
                        var result
                    ]
                    }
                }
                || fallback is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom same }, var x, var y] }
                || !FreshCommandBindings(x, y) || !kind.Equals(same)
                || !TryReadPatternAlias(alias, out var state, out var shape)
                || !FreshCommandBindings(
                    token,
                    ignored,
                    reason,
                    state
                ) || !DistinctBindings(token, reason, state)
                || shape is not MapPattern
                {
                    Fields: [
                        { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable expected }
                ]
                } || token.Name != expected.Name || reason.Name != first.Name || reason.Name != second.Name
                || TermOrder.Compare(except.Value, skip.Value, exact: true) != 0 || actual.Name != state.Name
                || !TryResolveOrdinaryCallTarget(effect, out var module)
                || !AttributeLiteral.TryNormalizeConstant(result, out var terminal)
                || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out var other)
                || TermOrder.Compare(other, defaultValue, exact: true) != 0)
            {
                return null;
            }

            return new CommandInfo(
                kind,
                tag,
                category,
                key,
                skip.Value,
                new EntryCall(
                    effect,
                    module,
                    [],
                    []
                ),
                terminal,
                other
            );
        }

        private CommandArm? ReadCommandArm(
            Clause clause,
            bool isDefault,
            Atom callTag,
            ref Atom? ownerKey
        )
        {
            if (clause is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, AliasPattern from] },
                        var selector, var source
                    ]
                } || !tag.Equals(callTag) || !TryReadPatternAlias(from, out var address, out var pair)
                || pair is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable principal, var opaque] }
                || !DistinctBindings(address, principal))
            {
                return null;
            }

            Erlang.Pattern.Variable? state = null;
            if (source is AliasPattern mapAlias)
            {
                if (!TryReadPatternAlias(mapAlias, out state, out var map) || IsWildcard(state))
                {
                    return null;
                }
                source = map;
            }
            if (source is not MapPattern
                {
                    Fields: [
                        { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable actual }
            ]
                } || actual.Name != principal.Name || ownerKey is not null && !ownerKey.Equals(key))
            {
                return null;
            }
            ownerKey = key;
            var bindings = new List<Erlang.Pattern> { address, principal, opaque };
            if (state is not null)
            {
                bindings.Add(state);
            }

            Atom? command = null;
            Erlang.Pattern? payload = null;
            if (isDefault)
            {
                bindings.Add(selector);
            }
            else if (selector is Erlang.Pattern.List
            {
                Items: [Erlang.Pattern.Literal { Value: Atom op }, ..], Tail: null
            } list && list.Items.Count <= 2)
            {
                command = op;
                if (list.Items.Count == 2)
                {
                    payload = list.Items[1];
                    bindings.Add(payload);
                }
            }
            else
            {
                return null;
            }

            if (!FreshCommandBindings(bindings.ToArray()))
            {
                return null;
            }

            var body = clause.Body;
            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable named, Value: var constant }, var output
            ]
                } && !IsWildcard(named) && FreshCommandBindings([.. bindings, named])
                && AttributeLiteral.TryNormalizeConstant(constant, out var value)
                && ReadReplyProduct(output, address.Name, named.Name) is { State: null } fixedValue)
            {
                return new CommandArm(command, payload is not null, fixedValue with { Value = value });
            }

            if (ReadReplyProduct(body, address.Name, null) is { State: null } literal)
            {
                return new CommandArm(command, payload is not null, literal);
            }

            if (isDefault || state is null)
            {
                return null;
            }

            if (body is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable item] } update,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                                Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable next, ..
                            ]
                        } product], Body: var pass
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var alternative }
                    ]
                } && payload is Erlang.Pattern.Variable argument && !IsWildcard(argument)
                && input.Name == state.Name && item.Name == argument.Name
                && !IsWildcard(next) && !IsWildcard(other)
                && FreshCommandBindings([.. bindings, next]) && FreshCommandBindings([.. bindings, other])
                && TryResolveOrdinaryCallTarget(update, out var module)
                && ReadReplyProduct(alternative, address.Name, other.Name) is { State: null } fail)
            {
                ReplyProduct? response;
                Term? wrapper = null;
                if (product.Items.Count == 2)
                {
                    response = ReadReplyProduct(pass, address.Name, null);
                }
                else if (product.Items is [_, _, Erlang.Pattern.Variable result] && !IsWildcard(result)
                    && pass is Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable wrapped,
                            Value: Expr.Tuple { Items: [Expr.Literal label, Expr.Variable transferred] }
                        }, var terminal
                    ]
                    } && result.Name == transferred.Name && !IsWildcard(wrapped)
                    && FreshCommandBindings([.. bindings, next, result, wrapped]))
                {
                    response = ReadReplyProduct(terminal, address.Name, wrapped.Name);
                    wrapper = label.Value;
                }
                else
                {
                    return null;
                }

                return response is not null && response.State == next.Name
                    ? new CommandArm(command, true, response)
                    {
                        Update = new EntryCall(
                            update,
                            module,
                            [],
                            []
                        ),
                        Success = success,
                        Wrapper = wrapper,
                        Failure = fail
                    } : null;
            }

            if (payload is not null || body is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: MapPattern
                        {
                            Fields: [
                                { Key: Expr.Literal { Value: Atom field }, Value: Erlang.Pattern.Variable receiver }
                    ]
                        }, Value: Expr.Variable lookup
                    } read,
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable returned, Value: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable original] } effect, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }],
                                Body: Expr.Call
                                {
                                    Arguments: [
                                Expr.RecordAccess { Value: Expr.Variable record } access, Expr.Literal { Value: Atom method },
                                Expr.List { Items: [Expr.Variable forwarded] } args
                            ]
                                } apply
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable propagate }
                    ]
                        }
                    },
                var end
            ]
                } || !DistinctBindings(receiver, error, returned) || !FreshCommandBindings([.. bindings, receiver, returned, error])
                || lookup.Name != state.Name || original.Name != state.Name || receiver.Name != record.Name
                || forwarded.Name != receiver.Name || error.Name != propagate.Name
                || args.Tail is not null && !IsNilExpression(args.Tail)
                || !IsApplyBif(apply) || access.SourceLine != apply.SourceLine || !TryResolveOrdinaryCallTarget(effect, out var remote)
                || ReadReplyProduct(end, address.Name, returned.Name) is not { State: null } finished)
            {
                return null;
            }

            return new CommandArm(command, false, finished)
            {
                Finish = new CommandFinish(
                    read,
                    field,
                    new EntryCall(
                        effect,
                        remote,
                        [],
                        []
                    ),
                    ok,
                    access,
                    apply,
                    method
                )
            };
        }


        private bool TryEmitCommandReplies(FunctionDefinition function)
        {
            if (function.Clauses.Count < 7 || function.Clauses[^1] is not { Guard: null } last
                || !HasUnconditionalParameters(last) || !AttributeLiteral.TryNormalizeConstant(last.Body, out var otherwise)
                || ReadCommandInfo(function.Clauses[0], function.Clauses[1], otherwise) is not { } info
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom request }, var sender
                    ]
                    }, var discard, var ignored]
                } rejected || !FreshCommandBindings(sender, discard, ignored)
                || !AttributeLiteral.TryNormalizeConstant(rejected.Body, out var refuse))
            {
                return false;
            }

            Atom? ownerKey = null;
            var alternatives = new SortedDictionary<Atom, CommandArm>(AtomDispatchOrder);
            if (ReadCommandArm(
                function.Clauses[^3],
                true,
                request,
                ref ownerKey
            ) is not { } fallback)
            {
                return false;
            }
            foreach (var clause in function.Clauses.Skip(2).SkipLast(3))
            {
                if (ReadCommandArm(
                    clause,
                    false,
                    request,
                    ref ownerKey
                ) is not { Command: { } key } arm
                    || !alternatives.TryAdd(key, arm))
                {
                    return false;
                }
            }

            var ordered = alternatives.Values.Reverse().ToArray();
            if (ordered.Length < 2 || ordered.Where(row => row.Finish is not null).ToArray() is not [var closing])
            {
                return false;
            }

            static bool Same(ReplyProduct a, ReplyProduct b) => a.Tag.Equals(b.Tag)
                && a.State is null && b.State is null && a.Prefix.Length == b.Prefix.Length
                && a.Prefix.Zip(b.Prefix).All(pair => TermOrder.Compare(pair.First, pair.Second, exact: true) == 0)
                && (a.Value is null && b.Value is null || a.Value is not null && b.Value is not null
                    && TermOrder.Compare(a.Value, b.Value, exact: true) == 0);

            var exits = new Dictionary<CommandArm, CommandArm>();
            var orderedConstants = ordered.Where(row => row.Finish is null && row.Update is null).ToArray();
            foreach (var row in orderedConstants)
            {
                exits[row] = orderedConstants.Last(other => Same(row.Reply, other.Reply));
            }

            var updates = ordered.Where(row => row.Update is not null).ToArray();
            if (updates.Length == 0 || updates.Any(row => !Same(row.Failure!, updates[^1].Failure!)))
            {
                return false;
            }

            foreach (var row in ordered)
            {
                row.Entry = Label();
                if (row.Finish is not null)
                {
                    row.More = Label();
                    row.Join = Label();
                }
                else if (row == updates[^1] || exits.Any(pair => pair.Key != row && pair.Value == row))
                {
                    row.Shared = Label();
                }
            }

            int unknown = Label();
            int denied = Label();
            int signal = Label();
            int skipped = Label();
            int unmatched = Label();
            int badRecord = Label();
            int missing = Label();
            owner.Op(IsTuple, LabelTag, signal);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, unmatched);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(request);
            owner.EmitTuplePart(0, 1, 0);
            EmitTupleArityGuard(0, 2, denied);
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitNonemptyList(1, unknown);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            EmitAtomMatrixSelection(4, unknown, alternatives.Select(pair => (pair.Key, pair.Value.Entry)));

            void Authorize(int fail)
            {
                EmitMapTypeTest(2, denied);
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    fail,
                    (ownerKey!, XRegisterTag, 1)
                );
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 3);
            }

            foreach (var row in ordered)
            {
                Mark(row.Entry);
                if (row.Extra)
                {
                    owner.EmitNonemptyList(1, unknown);
                    if (row.Update is not null)
                    {
                        owner.EmitListParts(
                            1,
                            XRegisterTag,
                            4,
                            XRegisterTag,
                            1
                        );
                    }
                    else
                    {
                        owner.Op(GetTail, XRegisterTag, 1);
                        owner.Operand(XRegisterTag, 1);
                    }
                }
                owner.EmitNilTest(XRegisterTag, 1, unknown);
                if (exits.TryGetValue(row, out var exit))
                {
                    if (exit != row)
                    {
                        JumpTo(exit.Shared);
                        continue;
                    }
                    if (row.Shared != 0)
                    {
                        Mark(row.Shared);
                    }
                    Authorize(unknown);
                    EmitOwnedRecordHeap(row.Reply.Words, 1);
                    EmitReplyProduct(
                        row.Reply,
                        XRegisterTag,
                        0,
                        null
                    );
                    continue;
                }

                Authorize(unknown);
                if (row.Update is { } update)
                {
                    EmitFrameAllocation(5, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitEntryCall(update, owner.lastEmittedLine);
                    int arity = row.Wrapper is null ? 2 : 3;
                    owner.EmitRecordTest(
                        updates[^1].Shared,
                        XRegisterTag,
                        0,
                        row.Success!,
                        arity
                    );
                    EmitOwnedRecordHeap(row.Reply.Words + (row.Wrapper is null ? 0 : 3), 1);
                    if (row.Wrapper is { } tag)
                    {
                        owner.EmitTuplePart(0, 1, 1);
                        owner.EmitTuplePart(0, 2, 0);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(tag);
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.EmitTuplePart(0, 1, 0);
                    }
                    EmitReplyProduct(
                        row.Reply,
                        YRegisterTag,
                        0,
                        1
                    );
                    if (row.Shared > 0)
                    {
                        Mark(row.Shared);
                        EmitOwnedRecordHeap(row.Failure!.Words, 1);
                        EmitReplyProduct(
                            row.Failure,
                            YRegisterTag,
                            0,
                            1
                        );
                    }
                    continue;
                }

                var end = row.Finish!;
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    missing,
                    (end.Key, XRegisterTag, 1)
                );
                EmitFrameAllocation(3, 3);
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
                owner.MoveToX0(XRegisterTag, 2);
                EmitEntryCall(end.Effect, owner.lastEmittedLine);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                owner.EmitAtomTest(0, end.Success.Name, row.More);
                owner.EmitRecordTest(
                    badRecord,
                    YRegisterTag,
                    1,
                    Term.A(end.Access.Name),
                    end.Access.Arity
                );
                EmitSavedRecordField(1, end.Access.Index, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(end.Method, 2);
                owner.MoveToX0(YRegisterTag, 1);
                EmitFrameInitialization(0, 2);
                owner.EmitCallLine(end.Apply, owner.lastEmittedLine);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
                JumpTo(row.Join);
                Mark(row.More);
                owner.MoveToX0(YRegisterTag, 0);
                Mark(row.Join);
                EmitOwnedRecordHeap(row.Reply.Words, 1);
                EmitReplyProduct(
                    row.Reply,
                    YRegisterTag,
                    2,
                    3
                );
            }

            Mark(unknown);
            Authorize(denied);
            EmitOwnedRecordHeap(fallback.Reply.Words, 1);
            EmitReplyProduct(
                fallback.Reply,
                XRegisterTag,
                0,
                null
            );
            Mark(denied);
            owner.EmitConstant(refuse, 0);
            owner.instructions.WriteByte(Return);
            Mark(signal);
            owner.EmitAtomTest(0, info.Signal.Name, unmatched);
            owner.EmitRecordTest(
                unmatched,
                XRegisterTag,
                1,
                info.Tag,
                5
            );
            owner.EmitTuplePart(1, 2, 0);
            owner.EmitAtomTest(0, info.Category.Name, unmatched);
            EmitMapTypeTest(2, unmatched);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                unmatched,
                (info.Field, XRegisterTag, 0)
            );
            owner.EmitTuplePart(1, 1, 3);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(3, 0);
            owner.EmitTuplePart(1, 4, 0);
            owner.Op(ExactNotEqualTest, LabelTag, skipped);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(info.Skip);
            owner.MoveToX0(XRegisterTag, 2);
            EmitEntryCall(info.Effect, owner.lastEmittedLine);
            Mark(skipped);
            owner.EmitConstant(info.Result, 0);
            owner.EmitFrameReturn(0);
            Mark(unmatched);
            owner.EmitConstant(info.Fallback, 0);
            owner.instructions.WriteByte(Return);
            Mark(badRecord);
            owner.EmitLine(CallLocation(closing.Finish!.Apply, location));
            owner.Op(BadRecord, YRegisterTag, 1);
            Mark(missing);
            var access = closing.Finish.Read;
            owner.EmitLine(new BeamSourceLocation(access.PreprocessorFile, access.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 2);

            return true;
        }
    }
}
