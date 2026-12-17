using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A regular call edge back into the same SCC can only yield a value from
        // another normal exit of that SCC. Gather all such exits, including all
        // branches, before dropping arity, tag and singleton-atom checks.
        private bool HasOnlyProjectionOutcomes(Expr.Call root, Atom[] atoms, Atom[]? pairTags)
        {
            var visited = new HashSet<(string, int)>();
            var values = new HashSet<Atom>();
            var tags = new HashSet<Atom>();

            bool sawPair = false;

            return Visit(root) && values.SetEquals(atoms) && (pairTags is null ? sawPair : tags.SetEquals(pairTags));

            bool Visit(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Sequence { Items: [.., var last] }:
                        return Visit(last);
                    case Expr.Block block:
                        return Visit(block.Body);
                    case Expr.Case choice:
                        return choice.Clauses.All(c => Visit(c.Body));
                    case Expr.If guard:
                        return guard.Clauses.All(c => Visit(c.Body));
                    case Expr.Literal { Value: Atom value }:
                        values.Add(value);

                        return true;
                    // A tuple discriminator needs only arity when the caller
                    // binds both fields without testing a tag.
                    case Expr.Tuple { Items.Count: 2 } when pairTags is null:
                    case Expr.Literal { Value: TupleTerm { Items.Count: 2 } } when pairTags is null:
                        sawPair = true;

                        return true;
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, _] }:
                        tags.Add(tag);

                        return true;
                    case Expr.Literal { Value: TupleTerm { Items: [Atom key, _] } }:
                        tags.Add(key);

                        return true;
                    case Expr.Call { Module: null, DynamicRemote: false } local:
                        var signature = (local.Function, local.Arguments.Count);

                        return !owner.IsDeclaredNative(signature) && localFunctions.TryGetValue(signature, out var target)
                            && target.Clauses.Count != 0
                            && (!visited.Add(signature) || target.Clauses.All(c => Visit(c.Body)));
                    default:
                        return false;
                }
            }
        }

        private void EmitAtomOrPairCheck(int failure)
        {
            owner.Op(IsTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
        }

        private void EmitProjectedPairResult(Atom tag, int slots)
        {
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitOutcomePredicate(FunctionDefinition function)
        {
            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable first] } test, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } yes }],
                            Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recurse
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } no }],
                            Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                        }
                        ]
                    } choice
                },
                { Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } }
            ] && IsEmptyListPattern(nil) && DistinctBindings(item, tail) && first.Name == item.Name
                && recurse.Function == function.Name && next.Name == tail.Name
                && TryResolveOrdinaryCallTarget(test, out var module) && module is not null
                && !owner.HasBooleanCallResult(test, isLocal: false))
            {
                int info = owner.nextLabel - 2;
                int step = Label();
                int stop = Label();
                int finish = Label();
                int invalid = Label();
                owner.EmitNonemptyList(0, finish);
                EmitFrameAllocation(1, 1);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                EmitEntryCall(new(
                    test,
                    module,
                    [],
                    []
                ));
                EmitAtomMatrixSelection(0, invalid, [(no, stop), (yes, step)]);
                Mark(step);
                owner.MoveToX0(YRegisterTag, 0);
                EmitPreparedFrameTail(new(
                    recurse,
                    null,
                    [],
                    []
                ), CallLocation(test, location), 1);
                Mark(stop);
                owner.EmitFrameReturn(1);
                Mark(finish);
                owner.EmitNilTest(XRegisterTag, 0, info);
                owner.EmitConstant(yes, 0);
                owner.instructions.WriteByte(Return);
                Mark(invalid);
                var at = CaseSourceLocation(choice);
                EmitCaseEnd(at == CallLocation(test, location) ? null : at);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: var check,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } positive }],
                            Body: Expr.Case
                            {
                                Value: var inspect, Clauses: [
                                { Guard: null, Patterns: [var pattern], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } },
                                { Guard: null, Patterns: [var any], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } }
                                ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } negative }],
                            Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                        }
                        ]
                    }
                }
            ] || IsWildcard(input) || !IsEffectWildcard(any) || ReadProjectionChain(check, input.Name) is not { } selector
                || !HasOnlyProjectionOutcomes(selector[^1].Call, [positive, negative], [])
                || ReadProjectionChain(inspect, input.Name) is not { } read
                || ReadClosedTuplePatternLiteral(pattern) is not TupleTerm literal
                || ReadCallResultUnion(read[^1].Call) != (AtomTypeBits | TupleTypeBits))
            {
                return false;
            }

            int failed = Label();
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var previous = EmitProjectionChain(selector);
            owner.EmitAtomTest(0, positive.Name, failed);
            owner.MoveToX0(YRegisterTag, 0);
            EmitRangeTrim(1, 0);
            EmitProjectionChain(read, previous);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.LiteralOperand(literal);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(failed);
            owner.EmitConstant(negative, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitEmptyListDefaults(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var a, var b], Body: var result },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, var empty],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable source, Expr.Call { Arguments: [Expr.Variable same] } fill, var seed
                    ]
                    } build
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable first, Expr.Variable second, var other
                    ]
                    } forward
                }
            ] || !IsEmptyListPattern(a) || !IsEmptyListPattern(b) || !IsEmptyListPattern(empty)
                || !AttributeLiteral.TryNormalizeConstant(result, out var constant) || !IsNilExpression(seed) || !IsNilExpression(other)
                || IsWildcard(input) || !DistinctBindings(left, right) || source.Name != input.Name || same.Name != input.Name
                || left.Name != first.Name || right.Name != second.Name || build.Function != forward.Function
                || !entries.ContainsKey((build.Function, 3)) || !TryResolveOrdinaryCallTarget(fill, out var module))
            {
                return false;
            }

            int check = Label();
            int tail = Label();
            owner.EmitNilTest(XRegisterTag, 0, check);
            owner.EmitNilTest(XRegisterTag, 1, tail);
            owner.EmitConstant(constant, 0);
            owner.instructions.WriteByte(Return);
            Mark(check);
            owner.EmitNilTest(XRegisterTag, 1, tail);
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitEntryCall(new(
                fill,
                module,
                [],
                []
            ));
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(Nil.Value, 2);
            owner.MoveToX0(YRegisterTag, 0);
            EmitPreparedFrameTail(new(
                build,
                null,
                [],
                []
            ), CallLocation(fill, location), 1);
            Mark(tail);
            owner.EmitConstant(Nil.Value, 2);
            EmitRegisterTailTarget(forward, 3);

            return true;
        }

        private bool TryEmitZippedPairResults(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a], Tail: Erlang.Pattern.Variable left },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable b], Tail: Erlang.Pattern.Variable right },
                        Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable arg1, Expr.Variable arg2, Expr.Variable initial] } step,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom pass }, Erlang.Pattern.Variable next
                            ]
                            }], Body: Expr.Call forward
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom fail }, Erlang.Pattern.Variable rest
                                ]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call recurse,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var any, Erlang.Pattern.Variable result] }],
                                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom output }, Expr.Variable value] }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Literal returned }
                                    ]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom none }], Body: Expr.Literal unchanged }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [var nil1, var nil2, Erlang.Pattern.Variable last],
                    Body: Expr.Tuple { Items: [Expr.Literal first, Expr.Variable final] }
                }
            ] || !IsEmptyListPattern(nil1) || !IsEmptyListPattern(nil2) || IsWildcard(last) || final.Name != last.Name
                || !DistinctBindings(
                    a,
                    left,
                    b,
                    right,
                    state,
                    next
                ) || !DistinctBindings(
                    a,
                    left,
                    b,
                    right,
                    state,
                    rest,
                    result
                )
                || a.Name != arg1.Name || b.Name != arg2.Name || state.Name != initial.Name || !IsEffectWildcard(any)
                || result.Name != value.Name || !missing.Equals(none) || !missing.Equals(returned.Value) || !none.Equals(unchanged.Value)
                || !pass.Equals(first.Value) || pass.Equals(fail) || !fail.Equals(output)
                || !Self(
                    forward,
                    left.Name,
                    right.Name,
                    next.Name
                ) || !Self(
                    recurse,
                    left.Name,
                    right.Name,
                    rest.Name
                )
                || !HasOnlyProjectionOutcomes(step, [none], [pass, fail])
                || !HasOnlyProjectionOutcomes(recurse, [none], [pass, fail]))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int remap = Label();
            int absent = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.EmitNonemptyList(1, info);
            EmitFrameAllocation(5, 2);
            owner.MoveRegister(
                XRegisterTag,
                4,
                YRegisterTag,
                1
            );
            owner.EmitListParts(
                1,
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 3);
            EmitEntryCall(new(
                step,
                null,
                [],
                []
            ));
            EmitAtomOrPairCheck(absent);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(1, pass.Name, remap);
            Restore();
            EmitPreparedFrameTail(new(
                forward,
                null,
                [],
                []
            ), CallLocation(step, location), 2);
            Mark(remap);
            Restore();
            EmitFrameInitialization(0, 2);
            EmitEntryCall(new(
                recurse,
                null,
                [],
                []
            ), CallLocation(step, location));
            EmitAtomOrPairCheck(absent);
            EmitProjectedPairResult(output, 2);
            Mark(absent);
            owner.EmitConstant(none, 0);
            owner.EmitFrameReturn(2);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, info);
            owner.EmitNilTest(XRegisterTag, 1, info);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(first.Value);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;

            void Restore()
            {
                owner.EmitOrderedTailMoves([(2, 0)], [], [(0, 1), (1, 0)]);
            }

            bool Self(
                Expr.Call call,
                string l,
                string r,
                string arg
            ) =>
                call is { DynamicRemote: false, Module: null, Arguments: [Expr.Variable x, Expr.Variable y, Expr.Variable st] }
                && call.Function == function.Name && x.Name == l && y.Name == r && st.Name == arg;
        }
    }
}
