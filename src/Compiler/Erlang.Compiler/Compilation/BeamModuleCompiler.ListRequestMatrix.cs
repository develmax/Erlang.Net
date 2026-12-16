using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ListRequestState(
            Atom Key,
            Erlang.Pattern.Variable Sender,
            Erlang.Pattern.Variable? State,
            HashSet<string> Bound
        );

        private static ListRequestState? ReadListRequestState(Clause clause, Atom kind)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal tag, AliasPattern alias] }, _, var shape]
                } || !tag.Value.Equals(kind) || !TryReadPatternAlias(alias, out var sender, out var pair)
                || pair is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable ownerKey, Erlang.Pattern.Variable unused] }
                || !DistinctBindings(sender, ownerKey))
            {
                return null;
            }

            var names = new HashSet<string>([sender.Name, ownerKey.Name], StringComparer.Ordinal);
            if (!BindRequestNames(names, unused))
            {
                return null;
            }

            if (shape is MapPattern map && ReadAtomMapFields(map) is [var shared] && shared.Variable.Name == ownerKey.Name)
            {
                return new(
                    shared.Key,
                    sender,
                    null,
                    names
                );
            }

            return ReadAliasedMapCell(shape) is { } column && column.Value.Name == ownerKey.Name && BindOnce(names, column.Map)
                ? new(
                    column.Key,
                    sender,
                    column.Map,
                    names
                ) : null;
        }

        private Action<int>? ReadStaticSignal(Clause row)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom signal }, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, _, ..]
                    } tuple, MapPattern map]
                } || ReadAtomMapFields(map) is not [var field] || !DistinctBindings(field.Variable)
                || !AttributeLiteral.TryNormalizeConstant(row.Body, out var result))
            {
                return null;
            }

            var tests = new List<(int Position, Atom Value)>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            int index = -1;
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is Erlang.Pattern.Variable v && BindRequestNames(names, v))
                {
                    if (v.Name == field.Variable.Name)
                    {
                        index = i;
                    }
                }
                else if (tuple.Items[i] is Erlang.Pattern.Literal { Value: Atom constant })
                {
                    tests.Add((i, constant));
                }
                else
                {
                    return null;
                }
            }

            if (index == -1)
            {
                return null;
            }

            return miss =>
            {
                owner.EmitAtomTest(0, signal.Name, miss);
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    1,
                    tag,
                    tuple.Items.Count
                );
                foreach (var test in tests)
                {
                    owner.EmitTuplePart(1, test.Position, 0);
                    owner.EmitAtomTest(0, test.Value.Name, miss);
                }

                EmitMapTypeTest(2, miss);
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    miss,
                    (field.Key, XRegisterTag, 0)
                );
                owner.EmitTuplePart(1, index, 1);
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitLiteralReturn(result);
            };
        }

        private bool TryEmitListRequestMatrix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses.Count < 6
                || function.Clauses.Any(row => row.Guard is not null)
                || function.Clauses[0].Patterns[0] is not Erlang.Pattern.Literal signalTag
                || ReadStaticSignal(function.Clauses[0]) is not { } signal
                || function.Clauses[1] is not { Patterns: [Erlang.Pattern.Literal repeated, Erlang.Pattern.Variable message, Erlang.Pattern.Variable info] } ignored
                || !BindRequestNames(new(StringComparer.Ordinal), message, info) || !repeated.Value.Equals(signalTag.Value)
                || !AttributeLiteral.TryNormalizeConstant(ignored.Body, out var noAction)
                || !HasUnconditionalParameters(function.Clauses[^1])
                || !AttributeLiteral.TryNormalizeConstant(function.Clauses[^1].Body, out var otherwise) || !otherwise.Equals(noAction)
                || function.Clauses[^2] is not
                {
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable from] },
                        Erlang.Pattern.Variable command, Erlang.Pattern.Variable data
                    ]
                } invalid
                || !BindRequestNames(
                    new(StringComparer.Ordinal),
                    from,
                    command,
                    data
                )
                || !AttributeLiteral.TryNormalizeConstant(invalid.Body, out var bad))
            {
                return false;
            }

            var requests = function.Clauses.Skip(2).SkipLast(2).ToArray();
            var emit = ReadForwardedListRequest(requests, kind) ?? ReadSelectedListRequests(requests, kind);
            if (emit is null)
            {
                return false;
            }

            int other = Label();
            int reject = Label();
            int unmatched = Label();
            var late = new List<Action>();
            owner.Op(IsTuple, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            EmitProvenTupleTag(
                0,
                kind,
                2,
                unmatched
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleCheck(0, 2, reject);
            emit(reject, late);
            Mark(reject);
            owner.EmitLiteralReturn(bad);
            Mark(other);
            signal(unmatched);
            Mark(unmatched);
            owner.EmitLiteralReturn(otherwise);
            foreach (var error in late)
            {
                error();
            }

            return true;
        }

        private void EmitRequestColumn(
            Atom key,
            int register,
            int rejected,
            int next
        )
        {
            EmitMapTypeTest(2, rejected);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                next,
                (key, XRegisterTag, register)
            );
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, register);
            owner.Operand(XRegisterTag, 3);
        }

        private Action<int, List<Action>>? ReadForwardedListRequest(Clause[] rows, Atom kind)
        {
            if (rows is not [
                {
                    Patterns: [_, Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Atom specific }], Tail: null }, _], Body: Expr.Call close
                } first,
                {
                    Patterns: [_, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable method], Tail: Erlang.Pattern.Variable args }, _],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: MapPattern map, Value: Expr.Variable source } match,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Call
                            {
                                Arguments: [
                                        Expr.RecordAccess { Value: Expr.Variable record } access,
                                        Expr.Variable name, Expr.List { Items: [Expr.Variable receiver], Tail: Expr.Variable tail }
                                    ]
                            } apply
                        }, var exit
                        ]
                    }
                } second
            ]
                || ReadListRequestState(first, kind) is not { State: { } state } leading
                || !MatchesVariables(close.Arguments, leading.Sender, state) || !TryResolveOrdinaryCallTarget(close, out var module)
                || ReadListRequestState(second, kind) is not { State: { } basis } rest || ReadAtomMapFields(map) is not [var handle]
                || !BindOnce(
                    rest.Bound,
                    method,
                    args,
                    handle.Variable,
                    result
                ) || source.Name != basis.Name
                || record.Name != handle.Variable.Name || receiver.Name != record.Name || method.Name != name.Name
                || tail.Name != args.Name || !IsApplyBif(apply) || access.Index <= 0 || access.Index >= access.Arity
                || ReadResponseEnvelope(exit, rest.Sender.Name) is not { Data: Expr.Variable answer } reply || result.Name != answer.Name)
            {
                return null;
            }

            return (reject, errors) =>
            {
                int next = Label();
                int bad = Label();
                int missing = Label();
                owner.EmitNonemptyList(1, reject);
                owner.EmitTuplePart(0, 0, 3);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
                owner.EmitAtomTest(4, specific.Name, next);
                owner.EmitNilTest(XRegisterTag, 1, next);
                EmitRequestColumn(
                    leading.Key,
                    5,
                    reject,
                    next
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                EmitRegisterTailTarget(close with { Module = module }, 2, location);
                Mark(next);
                EmitRequestColumn(
                    rest.Key,
                    5,
                    reject,
                    reject
                );
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    missing,
                    (handle.Key, XRegisterTag, 3)
                );
                owner.EmitRecordTest(
                    bad,
                    XRegisterTag,
                    3,
                    Term.A(access.Name),
                    access.Arity
                );
                EmitFrameAllocation(5, 1, 2);
                SaveOutgoingX(0, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 2);
                owner.EmitTuplePart(3, access.Index, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
                EmitBranchCall(apply with { Module = ErlangModuleNames.Module }, location);
                EmitComputedResponse(reply, 0, 1);
                errors.Add(() =>
                {
                    Mark(bad);
                    owner.Op(BadRecord, XRegisterTag, 3);
                });
                errors.Add(() => EmitColumnMatchFailure(
                    missing,
                    match,
                    XRegisterTag,
                    2
                ));
            };
        }

        private sealed record ListRequestArm(Atom Tag, Action<int, int, int> Emit, ResponseEnvelope? Reject);

        private Action? ReadConstantResponse(Expr body, ListRequestState row)
        {
            Expr? constant = null;
            if (body is Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var value }, var finish] }
                && BindOnce(row.Bound, name) && ReadResponseEnvelope(finish, row.Sender.Name) is { Data: Expr.Variable payload } reply
                && payload.Name == name.Name)
            {
                body = finish;
                constant = value;
            }

            if (ReadResponseEnvelope(body, row.Sender.Name) is not { } output
                || !AttributeLiteral.TryNormalizeConstant(constant ?? output.Data, out var result))
            {
                return null;
            }

            return () =>
            {
                EmitOwnedRecordHeap(output.Words, 1);
                EmitResponseEnvelope(
                    output,
                    null,
                    () => owner.LiteralOperand(result),
                    null
                );
            };
        }

        private Action<int, List<Action>>? ReadSelectedListRequests(Clause[] rows, Atom kind)
        {
            if (rows.Length < 3 || rows[^1].Patterns[1] is not Erlang.Pattern.Variable ignored
                || ReadListRequestState(rows[^1], kind) is not { } fallback || !BindRequestNames(fallback.Bound, ignored)
                || ReadConstantResponse(rows[^1].Body, fallback) is not { } final)
            {
                return null;
            }

            var arms = new List<ListRequestArm>();
            ResponseEnvelope? reject = null;
            foreach (var row in rows.SkipLast(1))
            {
                if (ReadListRequestState(row, kind) is not { } state || ReadListRequestArm(row, state) is not { } arm
                    || arms.Any(a => a.Tag.Equals(arm.Tag)))
                {
                    return null;
                }

                if (arm.Reject is { } response)
                {
                    if (reject is not null && (!reject.Tag.Equals(response.Tag) || !reject.Prefix.SequenceEqual(response.Prefix)))
                    {
                        return null;
                    }

                    reject = response;
                }
                arms.Add(arm);
            }

            return (bad, _) =>
            {
                int skip = Label();
                int failed = reject is null ? 0 : Label();
                var dispatch = arms.OrderByDescending(a => a.Tag, AtomDispatchOrder).Select(a => (Arm: a, Start: Label())).ToArray();
                owner.EmitTuplePart(0, 0, 3);
                owner.EmitNonemptyList(1, skip);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
                EmitAtomMatrixSelection(4, skip, dispatch.Reverse().Select(row => (row.Arm.Tag, row.Start)));
                var last = dispatch.LastOrDefault(row => row.Arm.Reject is not null).Arm;
                foreach (var (arm, start) in dispatch)
                {
                    Mark(start);
                    arm.Emit(bad, skip, failed);
                    if (ReferenceEquals(arm, last))
                    {
                        Mark(failed);
                        EmitComputedResponse(reject!, 0, 1);
                    }
                }

                Mark(skip);
                EmitRequestColumn(
                    fallback.Key,
                    1,
                    bad,
                    bad
                );
                final();
            };
        }

        private ListRequestArm? ReadListRequestArm(Clause clause, ListRequestState state)
        {
            if (clause.Patterns[1] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..], Tail: null } list
                || list.Items.Count > 2)
            {
                return null;
            }

            Erlang.Pattern.Variable? argument = null;
            if (list.Items.Count == 2)
            {
                if (list.Items[1] is not Erlang.Pattern.Variable variable || !BindRequestNames(state.Bound, variable))
                {
                    return null;
                }
                argument = variable;
            }

            if (ReadConstantResponse(clause.Body, state) is { } constant)
            {
                return new(
                    tag,
                    (bad, skip, _) =>
                {
                    if (argument is not null)
                    {
                        owner.EmitNonemptyList(1, skip);
                        owner.Op(GetTail, XRegisterTag, 1);
                        owner.Operand(XRegisterTag, 1);
                    }
                    owner.EmitNilTest(XRegisterTag, 1, skip);
                    EmitRequestColumn(
                        state.Key,
                        1,
                        bad,
                        skip
                    );
                    constant();
                },
                    null
                );
            }

            if (state.State is not { } map)
            {
                return null;
            }

            if (argument is null && clause.Body is Expr.Call direct && MatchesVariables(direct.Arguments, state.Sender, map)
                && TryResolveOrdinaryCallTarget(direct, out var target))
            {
                return new(
                    tag,
                    (bad, skip, _) =>
                {
                    owner.EmitNilTest(XRegisterTag, 1, skip);
                    EmitRequestColumn(
                        state.Key,
                        1,
                        bad,
                        skip
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                    EmitRegisterTailTarget(direct with { Module = target }, 2, location);
                },
                    null
                );
            }

            if (clause.Body is not Expr.Case
                {
                    Value: Expr.Call read, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable changed, Erlang.Pattern.Variable field]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable answer, Value: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom wrap }, Expr.Variable value]
                                }
                            }, var finish
                                ]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: var other }
                    ]
                }
                || !BindOnce(
                    state.Bound,
                    changed,
                    field,
                    answer,
                    error
                ) || field.Name != value.Name
                || ReadResponseEnvelope(finish, state.Sender.Name, changed.Name) is not { Data: Expr.Variable result } response
                || ReadResponseEnvelope(other, state.Sender.Name) is not { Data: Expr.Variable saved } reject
                || result.Name != answer.Name || saved.Name != error.Name || !TryResolveOrdinaryCallTarget(read, out var module)
                || !(argument is null ? MatchesVariables(read.Arguments, map)
                    : !IsWildcard(argument) && MatchesVariables(read.Arguments, map, argument)))
            {
                return null;
            }

            return new(
                tag,
                (bad, skip, failed) =>
            {
                if (argument is not null)
                {
                    owner.EmitNonemptyList(1, skip);
                    owner.EmitListParts(
                        1,
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                }
                owner.EmitNilTest(XRegisterTag, 1, skip);
                EmitRequestColumn(
                    state.Key,
                    1,
                    bad,
                    skip
                );
                EmitFrameAllocation(argument is null ? 3 : 5, 1);
                SaveOutgoingX(0, 0);
                if (argument is not null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                }
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(read with { Module = module }, location);
                owner.EmitRecordTest(
                    failed,
                    XRegisterTag,
                    0,
                    success,
                    3
                );
                EmitOwnedRecordHeap(response.Words + 3, 1);
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitTuplePart(0, 2, 0);
                EmitWrappingPair(wrap, 0);
                EmitResponseEnvelope(
                    response,
                    0,
                    () => owner.Operand(XRegisterTag, 0),
                    1
                );
            },
                reject
            );
        }
    }
}
