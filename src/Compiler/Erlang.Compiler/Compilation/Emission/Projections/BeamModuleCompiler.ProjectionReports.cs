using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitStateProjectionMatrix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [var ignored, Erlang.Pattern.Variable input],
                    Body: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable original] }
                } last || !HasUnconditionalParameters(last) || IsWildcard(input) || original.Name != input.Name)
            {
                return false;
            }

            var plans = new SortedDictionary<int, Action<int>>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable state] }
                    || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister || IsWildcard(state))
                {
                    return false;
                }

                var variables = tuple.Items.OfType<Erlang.Pattern.Variable>().ToArray();
                if (variables.Length != tuple.Items.Count - 1 || !DistinctBindings([state, .. variables]))
                {
                    return false;
                }

                int tag = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Literal);
                if (tag < 0 || tuple.Items[tag] is not Erlang.Pattern.Literal { Value: Atom selector })
                {
                    return false;
                }

                Expr.Call call;
                Term label;
                if (row.Body is Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call action },
                    Expr.Tuple { Items: [Expr.Literal status, Expr.Variable value] }
                ]
                    } && DistinctBindings([state, result, .. variables]) && result.Name == value.Name)
                {
                    call = action;
                    label = status.Value;
                }
                else if (row.Body is Expr.Tuple { Items: [Expr.Literal reply, Expr.Call invoke] })
                {
                    call = invoke;
                    label = reply.Value;
                }
                else
                {
                    return false;
                }

                if (call.Arguments.Count < 2 || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return false;
                }

                var registers = new Dictionary<string, int>(StringComparer.Ordinal);
                var reads = new List<(int Field, int Target)>();
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    if (tuple.Items[i] is Erlang.Pattern.Variable field)
                    {
                        int target = reads.Count == variables.Length - 1 ? 0 : 2 + reads.Count;
                        registers.Add(field.Name, target);
                        reads.Add((i, target));
                    }
                }

                var members = new List<int>();
                if (call.Arguments[0] is Expr.Tuple packed)
                {
                    foreach (var item in packed.Items)
                    {
                        if (item is not Expr.Variable member || !registers.TryGetValue(member.Name, out var source))
                        {
                            return false;
                        }

                        members.Add(source);
                    }

                    if (members.Count == 0)
                    {
                        return false;
                    }
                }
                else if (call.Arguments[0] is not Expr.Variable simple || !registers.TryGetValue(simple.Name, out var primary)
                    || primary != 0)
                {
                    return false;
                }

                var remaining = call.Arguments.Skip(1).ToArray();
                var moves = new List<(int Destination, int Source)>();
                var literals = new List<(int Destination, Term Value)>();
                for (int i = 0; i < remaining.Length; i++)
                {
                    if (remaining[i] is Expr.Variable parameter && parameter.Name == state.Name)
                    {
                        if (i != 0)
                        {
                            moves.Add((i + 1, 1));
                        }
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(remaining[i], out var term))
                    {
                        literals.Add((i + 1, term));
                    }
                    else
                    {
                        return false;
                    }
                }

                if (!plans.TryAdd(
                    tuple.Items.Count,
                    fail =>
                    {
                        owner.EmitTuplePart(0, tag, 2);
                        owner.EmitAtomTest(2, selector.Name, fail);
                        EmitFrameAllocation(2, 0, members.Count == 0 ? 0 : members.Count + 1);
                        foreach (var (field, destination) in reads)
                        {
                            owner.EmitTuplePart(0, field, destination);
                        }

                        if (members.Count > 0)
                        {
                            owner.EmitTupleHeader(XRegisterTag, members.Count);
                            foreach (int register in members)
                            {
                                owner.Operand(XRegisterTag, register);
                            }
                        }

                        owner.EmitOrderedTailMoves(moves, literals);
                        EmitBranchCall(call with { Module = module }, location);
                        EmitOwnedRecordHeap(3, 1);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(label);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitFrameReturn(0);
                    }
                ))
                {
                    return false;
                }
            }

            int fallback = Label();
            var arms = plans.Reverse().Select(plan => (plan.Key, plan.Value, Label: Label())).ToArray();
            owner.EmitTupleArityDispatch(fallback, arms.Reverse().Select(arm => (arm.Key, arm.Label)).ToArray());
            foreach (var (_, emit, label) in arms)
            {
                Mark(label);
                emit(fallback);
            }

            Mark(fallback);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitReportedPairMap(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var empty, var left, var right], Body: var nil },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom error },
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }
                            ]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Call log,
                                Expr.List { Items: [Expr.Variable unwrapped], Tail: Expr.Call recover }
                            ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom failed }, Erlang.Pattern.Variable reason
                            ]
                            }],
                            Body: Expr.Sequence { Items: [Expr.Call report, Expr.Call skip] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable value
                            ]
                            }],
                            Body: Expr.List { Items: [Expr.Variable forwarded], Tail: Expr.Call resume }
                        }
                    ]
                    } choice
                }
            ] || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !IsEffectWildcard(left) || !IsEffectWildcard(right)
                || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second,
                    field
                ) || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second,
                    reason
                )
                || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second,
                    value
                ) || !error.Equals(failed) || error.Equals(success)
                || !MatchesVariables(
                    read.Arguments,
                    head,
                    first,
                    second
                ) || !TryResolveOrdinaryCallTarget(read, out var target)
                || field.Name != unwrapped.Name || value.Name != forwarded.Name || !Recurs(recover) || !Recurs(resume) || !Recurs(skip)
                || log.Arguments is not [var fmt, Expr.List
                {
                    Items: [
                    Expr.Variable original, Expr.Tuple { Items: [Expr.Literal rebuilt, Expr.Variable member] }
                ], Tail: null
                }] || original.Name != head.Name || !rebuilt.Value.Equals(tag) || member.Name != field.Name
                || !AttributeLiteral.TryNormalizeConstant(fmt, out var text) || !TryResolveOrdinaryCallTarget(log, out var logger)
                || report.Arguments is not [var message, Expr.List { Items: [Expr.Variable item, Expr.Variable detail], Tail: null }]
                || item.Name != head.Name || detail.Name != reason.Name || !AttributeLiteral.TryNormalizeConstant(message, out var format)
                || !TryResolveOrdinaryCallTarget(report, out var reporter))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int accept = Label();
            int reject = Label();
            int discard = Label();
            int done = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(3, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            owner.EmitListParts(
                0,
                YRegisterTag,
                2,
                YRegisterTag,
                1
            );
            ReloadOutgoingY(2, 0);
            var at = EmitBranchCall(read with { Module = target }, location);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 0);
            var arms = new[] { (error, reject), (success, accept) };
            EmitAtomMatrixSelection(1, invalid, arms.OrderBy(item => item.Item1, AtomDispatchOrder));
            Mark(accept);
            Continue(
                resume,
                0,
                1,
                5,
                at
            );
            Mark(reject);
            owner.EmitRecordTest(
                discard,
                YRegisterTag,
                0,
                tag,
                2
            );
            var observed = Report(
                log with { Module = logger },
                text,
                0,
                1
            );
            Continue(
                recover,
                1,
                0,
                4,
                observed
            );
            Mark(discard);
            observed = Report(
                report with { Module = reporter },
                format,
                1,
                2
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                skip,
                null,
                [],
                []
            ), observed, 3);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, info);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            bool Recurs(Expr.Call next) => next is { Module: null, DynamicRemote: false } && next.Function == function.Name
                && MatchesVariables(
                    next.Arguments,
                    tail,
                    first,
                    second
                );

            BeamSourceLocation Report(
                Expr.Call call,
                Term prefix,
                int keep,
                int removed
            )
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    keep,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(removed, 5 - removed);
                owner.EmitConstant(prefix, 0);

                return EmitBranchCall(call, at);
            }

            void Continue(
                Expr.Call next,
                int result,
                int rest,
                int size,
                BeamSourceLocation previous
            )
            {
                ReloadOutgoingY(size - 2, 2);
                ReloadOutgoingY(size - 1, 1);
                ReloadOutgoingY(rest, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    result,
                    YRegisterTag,
                    size - 1
                );
                EmitRangeTrim(size - 1, 1);
                EmitBranchCall(next, previous);
                if (result == 0)
                {
                    ReturnSavedHead();

                    return;
                }

                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitSavedRecordField(0, 1, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(1);
            }
        }
    }
}
