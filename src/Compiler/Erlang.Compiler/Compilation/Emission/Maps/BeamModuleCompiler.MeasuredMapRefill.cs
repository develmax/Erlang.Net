using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RefillPlan(
            Expr.Match Lookup,
            Atom Receiver,
            Atom Callback,
            Expr.Match? Delayed,
            RecordApplyTarget Target,
            Expr.Call Invoke,
            Term Argument,
            Atom Tag,
            Atom Stop,
            Clause Alternate,
            Expr.Apply Transform,
            Expr.Call Convert,
            Expr.Call Store,
            Expr.Call Measure,
            Term[] Extra,
            Expr.Call Recur
        );

        private RefillPlan? ReadRefillPlan(FunctionDefinition function, Clause row)
        {
            bool deferred = function.Arity == 4;
            if (row.Patterns is not [Erlang.Pattern.Variable map, Erlang.Pattern.Variable buffer, ..]
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: MapPattern shape, Value: Expr.Variable source } lookup,
                        Expr.Case
                    {
                        Value: Expr.Call invoke,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable item] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                            ..,
                                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable converted,
                                    Value: Expr.Call
                                    {
                                        DynamicRemote: false, Module: not null,
                                        Arguments: [Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Variable argument] } transform]
                                    } convert
                                },
                                            Expr.Call store,
                                            Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Variable again, Expr.Variable target, Expr.Call measure, ..]
                                } recur
                                        ]
                            } sequence
                        },
                        { Patterns: [Erlang.Pattern.Literal { Value: Atom stop }] } alternate,
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }
                            ]
                    }
                    ]
                }
                || ReadAtomMapFields(shape) is not { } fields || fields.Length != (deferred ? 1 : 2)
                || source.Name != map.Name || invoke.Arguments is not [Expr.RecordAccess { Value: Expr.Variable name }, _, _]
                || ReadRecordApplyTarget(invoke, name.Name) is not { Arguments: [var sized] } accessor
                || !AttributeLiteral.TryNormalizeConstant(sized, out var amount) || item.Name != argument.Name
                || sequence.Items.Count != (deferred ? 4 : 3) || same.Name != other.Name
                || !MatchesVariables(store.Arguments, buffer, converted) || !TryResolveOrdinaryCallTarget(store, out var storeModule)
                || !TryResolveOrdinaryCallTarget(measure, out var testModule) || measure.Arguments is not [Expr.Variable measured, ..]
                || measured.Name != buffer.Name || recur.Function != function.Name || recur.Arguments.Count != function.Arity
                || again.Name != map.Name || target.Name != buffer.Name)
            {
                return null;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(bound, row.Patterns.OfType<Erlang.Pattern.Variable>().ToArray()) || !BindOnce(bound, fields.Select(f => f.Variable).ToArray())
                || !BindOnce(
                    bound,
                    item,
                    converted,
                    other
                ))
            {
                return null;
            }

            Expr.Match? delayed = null;
            if (deferred)
            {
                if (sequence.Items[0] is not Expr.Match { Pattern: MapPattern find, Value: Expr.Variable state } match
                    || state.Name != map.Name || ReadAtomMapFields(find) is not [var additional] || !BindOnce(bound, additional.Variable)
                    || row.Patterns[3] is not Erlang.Pattern.Variable required || recur.Arguments[3] is not Expr.Variable next || next.Name != required.Name)
                {
                    return null;
                }

                delayed = match;
                fields = [.. fields, additional];
            }

            var receiver = Array.FindIndex(fields, f => f.Variable.Name == name.Name);
            if (receiver < 0 || fields[1 - receiver].Variable.Name != callback.Name || deferred && receiver != 0)
            {
                return null;
            }

            var extra = new List<Term>();
            foreach (var expr in measure.Arguments.Skip(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(expr, out var value))
                {
                    return null;
                }
                extra.Add(value);
            }

            return new(
                lookup,
                fields[receiver].Key,
                fields[1 - receiver].Key,
                delayed,
                accessor,
                invoke,
                amount,
                tag,
                stop,
                alternate,
                transform,
                convert,
                store with { Module = storeModule },
                measure with { Module = testModule },
                extra.ToArray(),
                recur
            );
        }

        private void EmitRefillPlan(RefillPlan plan, Action<int, List<Action>> alternate, List<Action> errors)
        {
            bool deferred = plan.Delayed is not null;
            int width = plan.Recur.Arguments.Count;
            int receiver = deferred ? 4 : 2;
            int missing = Label();
            int invalid = Label();
            int other = Label();
            int identity = Label();
            if (deferred)
            {
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    missing,
                    (plan.Receiver, XRegisterTag, receiver)
                );
            }
            else
            {
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    missing,
                    (plan.Receiver, XRegisterTag, receiver),
                    (plan.Callback, XRegisterTag, 3)
                );
            }

            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                receiver,
                Term.A(plan.Target.Access.Name),
                plan.Target.Access.Arity
            );
            EmitFrameAllocation(width + 1, width);
            if (deferred)
            {
                SaveOutgoingX(3, 0);
                SaveOutgoingX(2, 1);
            }
            else
            {
                SaveOutgoingX(3, 0);
            }
            SaveOutgoingX(1, width - 2);
            SaveOutgoingX(0, width - 1);
            owner.EmitTuplePart(receiver, plan.Target.Access.Index, 0);
            if (deferred)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(plan.Argument, 1);
                owner.EmitConstant(plan.Target.Method, 3);
                owner.MoveToX0(XRegisterTag, receiver);
            }
            else
            {
                owner.EmitConstant(plan.Target.Method, 3);
                owner.EmitConstant(plan.Argument, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
            }

            var at = EmitPreparedApply(
                plan.Invoke,
                2,
                null,
                location
            );
            EmitCheckedPairSelector(plan.Tag, other, identity);
            if (plan.Delayed is { } match)
            {
                int failure = Label();
                EmitKnownMapFields(
                    YRegisterTag,
                    width - 1,
                    failure,
                    (plan.Callback, XRegisterTag, 1)
                );
                errors.Add(() => EmitColumnMatchFailure(
                    failure,
                    match,
                    YRegisterTag,
                    width - 1
                ));
            }
            owner.EmitTuplePart(0, 1, 0);
            if (deferred)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
            }
            else
            {
                ReloadOutgoingY(0, 1);
            }
            EmitRangeTrim(1, width - 1);
            owner.EmitArithmeticLine(plan.Transform.SourceLine, ref at);
            owner.Op(CallFun, BeamWire.UnsignedTag, 1);
            at = EmitBranchCall(plan.Convert, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(width - 3, 0);
            at = EmitBranchCall(plan.Store, at);
            for (int i = plan.Extra.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(plan.Extra[i], i + 1);
            }

            ReloadOutgoingY(width - 3, 0);
            at = EmitBranchCall(plan.Measure, at);
            var loads = new List<(int Destination, int Source)> { (0, width - 2), (1, width - 3) };
            if (deferred)
            {
                loads.Add((3, 0));
            }
            owner.EmitOrderedTailMoves([(2, 0)], [], loads);
            EmitPreparedFrameTail(new EntryCall(
                plan.Recur,
                null,
                [],
                []
            ), at, width - 1);
            Mark(other);
            owner.EmitAtomTest(0, plan.Stop.Name, identity);
            alternate(identity, errors);
            Mark(identity);
            owner.EmitFrameReturn(width);
            errors.Add(() => EmitColumnRecordFailure(
                invalid,
                plan.Target.Access,
                XRegisterTag,
                receiver
            ));
            errors.Add(() => EmitColumnMatchFailure(
                missing,
                plan.Lookup,
                XRegisterTag,
                0
            ));
        }

        private void EmitAccumulatorOperation(
            Expr.Binary operation,
            int live,
            Action operands,
            int destination,
            ref BeamSourceLocation at
        )
        {
            owner.EmitArithmeticLine(operation.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
            operands();
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitMeasuredMapRefill(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable left, Right: Expr.Variable right },
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable buffer, Erlang.Pattern.Variable count, Erlang.Pattern.Variable limit],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: MapPattern record, Value: Expr.Variable source } match,
                            Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call consume },
                            Expr.Tuple
                        {
                            Items: [
                                    Expr.Literal tag,
                                    Expr.Map
                            {
                                Base: Expr.Variable original, Fields: [
                                {
                                    Exact: false, Key: Expr.Literal key,
                                    Value: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable prior, Right: Expr.Variable add } update
                                }
                                        ]
                            },
                                    Expr.Variable result
                                ]
                        }
                        ]
                    }
                },
                {
                    Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable smaller, Right: Expr.Variable requested },
                    Patterns: [Erlang.Pattern.Variable map, Erlang.Pattern.Variable queue, Erlang.Pattern.Variable size, Erlang.Pattern.Variable wanted]
                } refill
            ]
                || left.Name != count.Name || right.Name != limit.Name || smaller.Name != size.Name || requested.Name != wanted.Name
                || ReadAtomMapFields(record) is not [var column] || !DistinctBindings(
                    input,
                    buffer,
                    count,
                    limit,
                    data,
                    column.Variable
                )
                || !DistinctBindings(
                    map,
                    queue,
                    size,
                    wanted
                ) || input.Name != source.Name || input.Name != original.Name
                || prior.Name != column.Variable.Name || add.Name != limit.Name || !column.Key.Equals(key.Value) || data.Name != result.Name
                || !MatchesVariables(consume.Arguments, buffer, limit) || !TryResolveOrdinaryCallTarget(consume, out var module)
                || ReadRefillPlan(function, refill) is not
                {
                    Alternate:
                    {
                        Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable actual, Right: Expr.Literal threshold },
                        Body: Expr.Call { DynamicRemote: false, Module: null } retry
                    }
                } plan
                || actual.Name != size.Name || retry.Function != function.Name || !MatchesVariables(
                    retry.Arguments,
                    map,
                    queue,
                    size,
                    size
                )
                || !HasClosedMapSource(function))
            {
                return false;
            }

            int low = Label();
            int missing = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, low);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                (column.Key, XRegisterTag, 2)
            );
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(consume with { Module = module }, location);
            EmitAccumulatorOperation(
                update,
                1,
                () =>
            {
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
            },
                1,
                ref at
            );
            EmitMapInstruction(
                false,
                0,
                2,
                2,
                1,
                destination: 1,
                sourceTag: YRegisterTag
            );
            owner.LiteralOperand(column.Key);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(low);
            var errors = new List<Action>();
            EmitRefillPlan(
                plan,
                (identity, _) =>
            {
                owner.Op(IsLess, LabelTag, identity);
                owner.LiteralOperand(threshold.Value);
                owner.Operand(YRegisterTag, 1);
                ReloadOutgoingY(1, 3);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(2, 1);
                ReloadOutgoingY(3, 0);
                EmitPreparedFrameTail(new EntryCall(
                    retry,
                    null,
                    [],
                    []
                ), location, 4);
            },
                errors
            );

            EmitColumnMatchFailure(
                missing,
                match,
                XRegisterTag,
                0
            );
            foreach (var error in errors)
            {
                error();
            }

            return true;
        }

        private Action<int, List<Action>>? ReadMeasuredExit(
            Clause alternative,
            Erlang.Pattern.Variable buffer,
            Erlang.Pattern.Variable state,
            Expr.Match lookup
        )
        {
            if (alternative is not
                {
                    Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call count, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable size],
                            Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable large, Right: Expr.Literal { Value: Integer threshold } },
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call read] }
                        },
                        {
                            Patterns: [Erlang.Pattern.Variable zero],
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable equal, Right: Expr.Literal expected },
                            Body: Expr.Literal done
                        }
                        ]
                    } check
                }
                || !DistinctBindings(state, buffer, size) || !DistinctBindings(state, buffer, zero)
                || lookup.Pattern is not MapPattern shape || ReadAtomMapFields(shape) is not { } fields
                || fields.Any(f => f.Variable.Name == size.Name || f.Variable.Name == zero.Name)
                || size.Name != large.Name || equal.Name != zero.Name || threshold.Value > long.MaxValue || threshold.Value < long.MinValue
                || !MatchesVariables(count.Arguments, buffer) || !MatchesVariables(read.Arguments, buffer, size)
                || !TryResolveOrdinaryCallTarget(count, out var from) || !TryResolveOrdinaryCallTarget(read, out var target))
            {
                return null;
            }

            return (identity, errors) =>
            {
                int small = Label();
                int invalid = Label();
                owner.EmitSlotKills([0, 2]);
                ReloadOutgoingY(1, 0);
                var at = EmitBranchCall(count with { Module = from }, location);
                owner.Op(IsLess, LabelTag, small);
                owner.LiteralOperand(threshold);
                owner.Operand(XRegisterTag, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(3, 0);
                EmitBranchCall(read with { Module = target }, at);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(tag, 0);
                owner.EmitFrameReturn(0);
                Mark(small);
                owner.Op(ExactEqualTest, LabelTag, invalid);
                owner.EmitTypedRegister(0, NumberTypeBits, upper: (long)threshold.Value);
                owner.LiteralOperand(expected.Value);
                owner.EmitConstant(done.Value, 0);
                owner.EmitFrameReturn(3);
                errors.Add(() =>
                {
                    Mark(invalid);
                    EmitCaseEnd(CaseSourceLocation(check));
                });
            };
        }
    }
}
