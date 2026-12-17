using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedPairDefaults(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || !owner.CoreMapCallsEnabled
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable argument, Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable kind,
                                Value: Expr.Call
                                {
                                    DynamicRemote: false, IsCoreMapDefault: true, Module: MapModuleNames.Module, Function: MapModuleNames.Get,
                                    Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable source, var initial]
                                }
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                                Value: Expr.Case
                                {
                                    Value: Expr.Variable selector,
                                    Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom alternate }], Body: var selected },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: var fallback }
                                    ]
                                }
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable data] },
                                Value: Expr.Call { Arguments.Count: 0 } load
                            } matched,
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable bound, Value: Expr.Map { Base: null, Fields.Count: > 0 } defaults
                            },
                            Expr.Call { Arguments: [Expr.Variable projected, Expr.Variable original] } tail
                        ]
                        }
                    }
                ] || !DistinctBindings(
                    argument,
                    input,
                    kind,
                    first,
                    second,
                    data,
                    bound
                )
                    || !IsWildcard(any) && !DistinctBindings(
                        argument,
                        input,
                        kind,
                        any
                    )
                    || source.Name != input.Name || selector.Name != kind.Name || projected.Name != bound.Name || original.Name != input.Name
                    || !AttributeLiteral.TryNormalizeConstant(initial, out var standard)
                    || !AttributeLiteral.TryNormalizeConstant(selected, out var left) || left is not TupleTerm { Items: [var a, var b] }
                    || !AttributeLiteral.TryNormalizeConstant(fallback, out var right) || right is not TupleTerm { Items: [var c, var d] }
                    || !TryResolveOrdinaryCallTarget(load, out var get)
                    || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            Expr.Call? compute = null;
            var fields = new SortedDictionary<Atom, int>(MapKeyOrder);
            foreach (var field in defaults.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom name } })
                {
                    return false;
                }
                int slot;
                if (field.Value is Expr.Variable variable)
                {
                    slot = variable.Name == first.Name ? 0 : variable.Name == second.Name ? 3 : variable.Name == kind.Name ? 1 : -1;
                    if (slot < 0)
                    {
                        return false;
                    }
                }
                else if (compute is null && field.Value is Expr.Call call && MatchesVariables(call.Arguments, data, argument)
                    && TryResolveOrdinaryCallTarget(call, out var operation))
                {
                    compute = call with { Module = operation };
                    slot = -1;
                }
                else
                {
                    return false;
                }
                if (!fields.TryAdd(name, slot))
                {
                    return false;
                }
            }
            if (compute is null)
            {
                return false;
            }

            int missing = Label();
            int decide = Label();
            int regular = Label();
            int join = Label();
            int invalid = Label();
            int reject = Label();
            EmitMapTypeTest(1, invalid);
            EmitBranchFrame(2, 3);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                missing,
                (key, XRegisterTag, 0)
            );
            SaveOutgoingX(0, 2);
            JumpTo(decide);
            Mark(missing);
            owner.EmitConstant(standard, 2, YRegisterTag);
            Mark(decide);
            owner.Op(ExactEqualTest, LabelTag, regular);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(alternate);
            owner.EmitConstant(b, 0, YRegisterTag);
            owner.EmitConstant(a, 1, YRegisterTag);
            JumpTo(join);
            Mark(regular);
            owner.EmitConstant(d, 0, YRegisterTag);
            owner.EmitConstant(c, 1, YRegisterTag);
            Mark(join);
            var at = EmitBranchCall(load with { Module = get }, location);
            owner.EmitRecordTest(
                reject,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(4, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            EmitRangeTrim(1, 4);
            at = EmitBranchCall(compute, at);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                fields.Count
            );
            foreach (var (keyName, index) in fields)
            {
                owner.LiteralOperand(keyName);
                owner.Operand(index == -1 ? XRegisterTag : YRegisterTag, Math.Max(0, index));
            }
            ReloadOutgoingY(2, 1);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), at, 4);
            Mark(invalid);
            EmitBadMapTuple(1);
            owner.EmitLine(default);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            EmitBinaryDetailBadMatch(reject, matched, load);

            return true;
        }

        private bool TryEmitMergedMapDecision(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable id, Erlang.Pattern.Literal { Value: Atom op },
                        Erlang.Pattern.Literal { Value: Atom nil }, Erlang.Pattern.Variable init],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable fresh, Value: Expr.Call make },
                        Expr.Call send
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.Variable choice, Erlang.Pattern.Variable old, Erlang.Pattern.Variable patch],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable subset,
                            Value: Expr.Call
                            {
                                Module: MapModuleNames.Module, Function: MapModuleNames.With, DynamicRemote: false,
                                Arguments: [var before, Expr.Variable previous]
                            } withOld
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable basis, Value: Expr.Case
                            {
                                Value: Expr.Variable kind, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom one }], Body: Expr.Variable a },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom two }], Body: Expr.Variable b }
                                ]
                            } select
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call merge },
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: MapModuleNames.Module, Function: MapModuleNames.With, DynamicRemote: false,
                                Arguments: [var after, Expr.Variable current]
                            } withNew,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: Expr.Call tail },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable changed], Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                                        Value: Expr.Call compare
                                    },
                                        Expr.Tuple
                                    {
                                        Items: [
                                            Expr.Literal rejection, Expr.Tuple
                                        {
                                            Items: [
                                                Expr.Literal reason, Expr.Literal scope, Expr.Variable lhs, Expr.Variable rhs
                                            ]
                                        }
                                        ]
                                    }
                                    ]
                                }
                            }
                            ]
                        }
                    ]
                    }
                } row
            ] || !HasUnconditionalParameters(row) || !DistinctBindings(id, init, fresh)
                || !MatchesVariables(make.Arguments, id, init) || !MatchesVariables(send.Arguments, fresh)
                || !TryResolveOrdinaryCallTarget(make, out var start) || !TryResolveOrdinaryCallTarget(send, out var finish)
                || !AttributeLiteral.TryNormalizeConstant(before, out var initial) || !AttributeLiteral.TryNormalizeConstant(after, out var final)
                || old.Name != previous.Name || choice.Name != kind.Name || subset.Name != a.Name || b.Name != old.Name
                || AtomDispatchOrder.Compare(one, two) >= 0
                || !MatchesVariables(merge.Arguments, basis, patch) || !TryResolveOrdinaryCallTarget(merge, out var combining)
                || updated.Name != current.Name || subset.Name != same.Name || !MatchesVariables(tail.Arguments, updated)
                || !TryResolveOrdinaryCallTarget(tail, out var done) || !MatchesVariables(compare.Arguments, subset, changed)
                || !TryResolveOrdinaryCallTarget(compare, out var diff) || first.Name != lhs.Name || second.Name != rhs.Name)
            {
                return false;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                subset,
                basis,
                updated,
                changed,
                first,
                second
            ))
            {
                return false;
            }

            int general = Label();
            int useInput = Label();
            int useSubset = Label();
            int join = Label();
            int changedMap = Label();
            int invalid = Label();
            int rejected = Label();
            owner.EmitAtomTest(1, op.Name, general);
            owner.EmitAtomTest(2, nil.Name, general);
            EmitFrameAllocation(4, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(make with { Module = start }, location);
            EmitPreparedFrameTail(new EntryCall(
                send,
                finish,
                [],
                []
            ), at, 0);

            Mark(general);
            EmitGeneralFrame(4, 3, 4);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(initial, 0);
            at = EmitBranchCall(withOld, location);
            SaveOutgoingX(0, 0);
            owner.Op(SelectValue, YRegisterTag, 3);
            owner.EmitMembershipSelectTable(rejected, [(one, useSubset), (two, useInput)]);
            Mark(useInput);
            ReloadOutgoingY(2, 0);
            JumpTo(join);
            Mark(useSubset);
            ReloadOutgoingY(0, 0);
            Mark(join);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(1, 4);
            at = EmitBranchCall(merge with { Module = combining }, at);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(final, 0);
            at = EmitBranchCall(withNew, at);
            owner.Op(ExactEqualTest, LabelTag, changedMap);
            owner.EmitTypedRegister(0, MapTypeBits);
            owner.EmitTypedRegister(0, MapTypeBits, registerTag: YRegisterTag);
            ReloadOutgoingY(3, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                done,
                [],
                []
            ), at, 4);
            Mark(changedMap);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(4, 0);
            EmitBranchCall(compare with { Module = diff }, at);
            EmitTupleArityGuard(0, 2, invalid);
            EmitOwnedRecordHeap(8, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(reason.Value);
            owner.LiteralOperand(scope.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(rejection.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(invalid);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(rejected);
            if (CaseSourceLocation(select) is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(CaseEnd, YRegisterTag, 3);

            return true;
        }
    }
}
