using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairOutcomeBranches(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, Erlang.Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: var evaluate,
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable checkedArg,
                                Right: Expr.Literal guardValue
                            },
                            Patterns: [Erlang.Pattern.Literal { Value: Atom yes }], Body: var missing
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                            Body: Expr.Case
                            {
                                Value: var probe,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom pass }], Body: var compare },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom fail }],
                                    Body: Expr.Call
                                    {
                                        Module: null, DynamicRemote: false, Arguments: [
                                                Expr.Variable source, Expr.Literal actual, Expr.Variable initial
                                            ]
                                    } again
                                }
                                    ]
                            } inner
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable kept] }
                        }
                        ]
                    } outer
                }
            ] || !DistinctBindings(left, right, state) || checkedArg.Name != right.Name || source.Name != left.Name
                || initial.Name != state.Name || again.Function != function.Name || !actual.Value.Equals(guardValue.Value)
                || !yes.Equals(accepted) || AtomDispatchOrder.Compare(yes, no) <= 0 || AtomDispatchOrder.Compare(pass, fail) <= 0
                || kept.Name != state.Name || ReadProjectionChain(evaluate, left.Name) is not { } test
                || ReadProjectionChain(probe, right.Name) is not { } check
                || missing is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: var read },
                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: var fill },
                    Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [
                            Expr.Variable arg1, Expr.Variable arg2, Expr.Variable arg3
                        ]
                        } visit,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var any, Erlang.Pattern.Variable bound] }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom resultTag }, Expr.Variable result] }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Literal returned }
                        ]
                    }
                ]
                } || !DistinctBindings(
                    left,
                    right,
                    state,
                    first,
                    second,
                    bound
                ) || !IsEffectWildcard(any)
                || arg1.Name != first.Name || arg2.Name != second.Name || arg3.Name != state.Name || result.Name != bound.Name
                || !absent.Equals(returned.Value) || ReadProjectionChain(read, left.Name) is not { } load
                || ReadProjectionChain(fill, first.Name) is not { } map || !HasOnlyProjectionOutcomes(visit, [absent], [yes, no])
                || compare is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Tuple { Items: [var item1, var item2] } },
                    Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Tuple { Items: [var item3, var item4] } },
                    Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable before, Right: Expr.Variable after },
                            Body: Expr.Call { Arguments: [var project, var transform, Expr.Variable context] } finish
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal mismatch }
                    ]
                    }
                ]
                } || !DistinctBindings(
                    left,
                    right,
                    state,
                    a,
                    b
                ) || !absent.Equals(mismatch.Value) || before.Name != a.Name
                || after.Name != b.Name || context.Name != state.Name || !TryResolveOrdinaryCallTarget(finish, out var module)
                || ReadProjectionChain(item1, right.Name) is not { } p || ReadProjectionChain(item2, right.Name) is not { } q
                || ReadProjectionChain(item3, left.Name) is not { } r || ReadProjectionChain(item4, left.Name) is not { } s
                || ReadProjectionChain(project, left.Name) is not { } x || ReadProjectionChain(transform, right.Name) is not { } y)
            {
                return false;
            }

            int choose = Label();
            int normal = Label();
            int examine = Label();
            int reject = Label();
            int retry = Label();
            int keep = Label();
            int badInner = Label();
            int badOuter = Label();
            EmitGeneralFrame(3, 3, 5);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                4
            );
            var previous = EmitProjectionChain(test);
            EmitAtomMatrixSelection(0, badOuter, [(no, keep), (yes, choose)]);
            Mark(choose);
            owner.Op(ExactEqualTest, LabelTag, normal);
            owner.Operand(YRegisterTag, 3);
            owner.LiteralOperand(guardValue.Value);
            owner.MoveToX0(YRegisterTag, 4);
            EmitFrameInitialization(3, 5);
            var site = EmitProjectionChain(load, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                4
            );
            site = EmitProjectionChain(map, site);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 4);
            EmitFrameInitialization(4, 5, 2);
            EmitEntryCall(new(
                visit,
                null,
                [],
                []
            ), site);
            EmitAtomOrPairCheck(reject);
            EmitProjectedPairResult(resultTag, 5);
            Mark(normal);
            owner.MoveToX0(YRegisterTag, 3);
            var checkedAt = EmitProjectionChain(check, previous);
            EmitAtomMatrixSelection(0, badInner, [(fail, retry), (pass, examine)]);
            Mark(examine);
            site = Pair(
                p,
                q,
                3,
                1,
                checkedAt
            );
            site = Pair(
                r,
                s,
                4,
                0,
                site
            );
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.EmitTypedRegister(1, TupleTypeBits, registerTag: YRegisterTag);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.MoveToX0(YRegisterTag, 4);
            EmitFrameInitialization(4, 5);
            EmitRangeTrim(2, 3);
            site = EmitProjectionChain(x, site);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            site = EmitProjectionChain(y, site);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 1);
            EmitPreparedFrameTail(new(
                finish,
                module,
                [],
                []
            ), site, 2);
            Mark(reject);
            owner.EmitConstant(absent, 0);
            owner.EmitFrameReturn(5);
            Mark(retry);
            owner.EmitConstant(actual.Value, 1);
            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 4);
            EmitPreparedFrameTail(new(
                again,
                null,
                [],
                []
            ), checkedAt, 5);
            Mark(keep);
            EmitStackPair(tag, 2, 5);
            EmitBooleanCaseFailure(badInner, CaseSourceLocation(inner));
            EmitBooleanCaseFailure(badOuter, CaseSourceLocation(outer));

            return true;

            BeamSourceLocation Pair(
                EntryCall[] firstCall,
                EntryCall[] secondCall,
                int sourceSlot,
                int slot,
                BeamSourceLocation at
            )
            {
                owner.MoveToX0(YRegisterTag, sourceSlot);
                at = EmitProjectionChain(firstCall, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    slot
                );
                owner.MoveToX0(YRegisterTag, sourceSlot);
                at = EmitProjectionChain(secondCall, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(slot == 0 ? XRegisterTag : YRegisterTag, 2, slot);
                owner.Operand(YRegisterTag, slot);
                owner.Operand(XRegisterTag, 0);

                return at;
            }
        }

        private bool TryEmitOutcomeReduction(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable acc
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: var fetch },
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable args, Expr.Variable initial] } step,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom none }], Body: Expr.Call skip },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                    Erlang.Pattern.Literal { Value: Atom fail }, var ignored
                                ]
                                }], Body: Expr.Call save
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                        Erlang.Pattern.Literal { Value: Atom pass }, Erlang.Pattern.Variable bound
                                    ]
                                }],
                                Body: Expr.Case
                                {
                                    Value: var test,
                                    Clauses: [
                                    {
                                        Guard: Expr.Binary
                                        {
                                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable checkedValue,
                                            Right: var empty
                                        },
                                        Patterns: [var accepted], Body: Expr.Tuple
                                        {
                                            Items: [
                                                    Expr.Literal success, Expr.Tuple { Items: [Expr.Variable head, Expr.Variable value] }
                                                ]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [var repeated], Body: Expr.Tuple
                                        {
                                            Items: [
                                                Expr.Literal wrapped, Expr.Call
                                            {
                                                Arguments: [Expr.List
                                                {
                                                    Items: [Expr.Variable first],
                                                    Tail: Expr.Variable rest
                                                }]
                                            } finish
                                            ]
                                        }
                                    },
                                    { Guard: null, Patterns: [var rejected], Body: Expr.Call next },
                                    { Guard: null, Patterns: [var otherwise], Body: Expr.Call keep }
                                        ]
                                }
                            }
                            ]
                        }
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [var nil, var wildcard, Erlang.Pattern.Variable final],
                    Body: Expr.Tuple { Items: [Expr.Literal last, Expr.Call { Arguments: [Expr.Variable end] } done] }
                }
            ] || !IsEmptyListPattern(nil) || !IsEffectWildcard(wildcard) || IsWildcard(final) || end.Name != final.Name
                || !DistinctBindings(
                    item,
                    tail,
                    context,
                    acc,
                    data,
                    bound
                ) || !IsEffectWildcard(ignored) || !IsEffectWildcard(otherwise)
                || args.Name != data.Name || initial.Name != context.Name || checkedValue.Name != acc.Name || !IsNilExpression(empty)
                || head.Name != item.Name || value.Name != bound.Name || first.Name != item.Name || rest.Name != acc.Name
                || pass.Equals(fail) || ReadProjectionChain(fetch, item.Name) is not { } project
                || ReadProjectionChain(test, item.Name) is not { } probe
                || ReadClosedTuplePatternLiteral(accepted) is not TupleTerm { Items: [Atom tag, Atom yes] } matched
                || !matched.Equals(ReadClosedTuplePatternLiteral(repeated))
                || ReadClosedTuplePatternLiteral(rejected) is not TupleTerm { Items: [Atom same, Atom no] }
                || !tag.Equals(same) || AtomDispatchOrder.Compare(yes, no) <= 0
                || !TryResolveOrdinaryCallTarget(finish, out var method) || !TryResolveOrdinaryCallTarget(done, out var target)
                || !HasOnlyProjectionOutcomes(step, [none], [pass, fail])
                || !HasOnlyProjectionOutcomes(probe[^1].Call, [none], [tag])
                || !ProvesStructuralValue(function, 2, new RequiredList()))
            {
                return false;
            }
            if (!Self(skip, false) || !Self(next, false) || !Self(save, true) || !Self(keep, true))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int selected = Label();
            int append = Label();
            int remember = Label();
            int advance = Label();
            int finishInput = Label();
            owner.EmitNonemptyList(0, finishInput);
            EmitGeneralFrame(3, 4, 5);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                4
            );
            owner.EmitListParts(
                0,
                YRegisterTag,
                2,
                YRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 2);
            var at = EmitProjectionChain(project);
            owner.MoveRegister(
                YRegisterTag,
                4,
                XRegisterTag,
                1
            );
            EmitEntryCall(new(
                step,
                null,
                [],
                []
            ), at);
            EmitAtomOrPairCheck(advance);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 0);
            owner.EmitAtomTest(1, pass.Name, remember);
            owner.MoveToX0(YRegisterTag, 2);
            at = EmitProjectionChain(probe, CallLocation(step, at));
            EmitAtomOrPairCheck(remember);
            owner.EmitTuplePart(0, 1, 0);
            EmitAtomMatrixSelection(0, remember, [(no, advance), (yes, selected)]);
            Mark(selected);
            owner.Op(IsNil, LabelTag, append);
            owner.EmitTypedRegister(3, ProperListTypeBits, registerTag: YRegisterTag);
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(success.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(5);
            Mark(append);
            Cons(0);
            EmitRangeTrim(5, 0);
            EmitEntryCall(new(
                finish,
                method,
                [],
                []
            ), at);
            ReturnPair(wrapped);
            Mark(remember);
            Cons(2);
            owner.MoveRegister(
                YRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 1);
            EmitPreparedFrameTail(new(
                save,
                null,
                [],
                []
            ), at, 5);
            Mark(advance);
            owner.MoveRegister(
                YRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 1);
            EmitPreparedFrameTail(new(
                skip,
                null,
                [],
                []
            ), at, 5);
            Mark(finishInput);
            owner.EmitNilTest(XRegisterTag, 0, info);
            EmitFrameAllocation(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitEntryCall(new(
                done,
                target,
                [],
                []
            ));
            ReturnPair(last);

            return true;

            bool Self(Expr.Call call, bool push)
            {
                if (call is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable l, Expr.Variable c, var prefix] }
                    || call.Function != function.Name || l.Name != tail.Name || c.Name != context.Name)
                {
                    return false;
                }

                return push ? prefix is Expr.List { Items: [Expr.Variable h], Tail: Expr.Variable t }
                    && h.Name == item.Name && t.Name == acc.Name : prefix is Expr.Variable old && old.Name == acc.Name;
            }

            void Cons(int register)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.Op(PutList, YRegisterTag, 2);
                owner.Operand(YRegisterTag, 3);
                owner.Operand(XRegisterTag, register);
            }

            void ReturnPair(Expr.Literal marker)
            {
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(marker.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }
        }
    }
}
