using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedProjectionPair(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal key, var collection] } member,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple pair], Tail: null },
                                    Value: var fetch
                                } matched,
                                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: var read },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable primary, Value: var transform },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable secondary, Value: var other },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable captured, Value: var extra },
                                    Expr.Case
                                {
                                    Value: var predicate,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                        Body: Expr.Variable keep
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                        Body: var build
                                    }
                                        ]
                                }
                                ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: var one },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: var two },
                                    Expr.Call { Arguments: [Expr.Variable source, Expr.Variable left, Expr.Variable right] } finish
                                ]
                            }
                        }
                        ]
                    }
                }
            ] || !DistinctBindings(input, a, b) || source.Name != input.Name || left.Name != a.Name || right.Name != b.Name
                || !TryResolveOrdinaryCallTarget(finish, out var module) || ReadProjectionChain(one, input.Name) is not { } x
                || ReadProjectionChain(two, input.Name) is not { } y || !TryResolveOrdinaryCallTarget(member, out var selector)
                || !ProjectionReturnsBoolean(new(
                    member,
                    selector,
                    [],
                    []
                ))
                || ReadProjectionChain(collection, input.Name) is not { } select || ReadProjectionChain(fetch, input.Name) is not { } load
                || pair.Items.Count < 2 || !pair.Items.All(p => p is Erlang.Pattern.Variable)
                || primary.Name != keep.Name || ReadProjectionChain(transform, first.Name) is not { } convert
                || ReadProjectionChain(other, input.Name) is not { } process || ReadProjectionChain(predicate, secondary.Name) is not { } test
                || !ProjectionReturnsBoolean(test[^1]))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                input,
                first,
                primary,
                secondary,
                captured
            ))
            {
                return false;
            }
            int field = -1;
            EntryCall[]? before = null;
            EntryCall[]? after = null;
            for (int index = 0; index < pair.Items.Count; ++index)
            {
                var variable = (Erlang.Pattern.Variable)pair.Items[index];
                if (IsWildcard(variable))
                {
                    continue;
                }
                if (!BindOnce(names, variable))
                {
                    return false;
                }
                if (ReadProjectionChain(read, variable.Name) is { } from && ReadProjectionChain(extra, variable.Name) is { } to)
                {
                    before = from;
                    after = to;
                    field = index;
                }
            }
            if (before is null || after is null
                || ReadTwoBranchBuilder(
                    build,
                    names,
                    primary.Name,
                    secondary.Name,
                    captured.Name
                ) is not { } emit)
            {
                return false;
            }

            int construct = Label();
            int fallback = Label();
            int reject = Label();
            EmitGeneralFrame(1, 1, 5);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                4
            );
            var selected = EmitProjectionChain(select);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key.Value, 0);
            EmitEntryCall(new(
                member,
                selector,
                [],
                []
            ), selected);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, fallback);
            owner.MoveToX0(YRegisterTag, 4);
            var site = EmitProjectionChain(load, CallLocation(member, selected));
            owner.EmitNonemptyList(0, reject);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitTupleArityGuard(1, pair.Items.Count, reject);
            owner.EmitNilTest(XRegisterTag, 2, reject);
            EmitRangeProjection(1, field, 3);
            owner.MoveToX0(YRegisterTag, 3);
            site = EmitProjectionChain(before, site);
            site = EmitProjectionChain(convert, site);
            owner.Op(Swap, YRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            site = EmitProjectionChain(process, site);
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            site = EmitProjectionChain(after, site);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 3);
            site = EmitProjectionChain(test, site);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, construct);
            owner.MoveToX0(YRegisterTag, 4);
            owner.EmitFrameReturn(5);
            Mark(construct);
            emit(site);
            Mark(fallback);
            owner.MoveToX0(YRegisterTag, 4);
            site = EmitProjectionChain(x, CallLocation(member, selected));
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveToX0(YRegisterTag, 4);
            site = EmitProjectionChain(y, site);
            owner.EmitOrderedTailMoves([(2, 0)], [], [(0, 4), (1, 3)]);
            EmitPreparedFrameTail(new(
                finish,
                module,
                [],
                []
            ), site, 5);
            EmitBinaryDetailBadMatch(reject, matched, load[^1].Call);

            return true;
        }

        private Action<BeamSourceLocation>? ReadTwoBranchBuilder(
            Expr expression,
            HashSet<string> names,
            string primary,
            string secondary,
            string captured
        )
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable baseValue, Value: Expr.Call
                        {
                            Arguments: [
                    Expr.Call { Arguments: [Expr.Literal key] } create, Expr.Literal or Expr.List { Items: [], Tail: null }
                ]
                        } init
                    },
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable first, Value: Expr.List
                        {
                            Items: [
                    Expr.Call { Arguments: [Expr.Literal left] } a
                ], Tail: null
                        }
                    },
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable second, Value: Expr.List
                        {
                            Items: [
                    Expr.Call
                            {
                                Arguments: [Expr.List
                                {
                                    Items: [
                        Expr.Call { Arguments: [Expr.Literal right] } b
                    ], Tail: Expr.Variable attachment
                                }]
                            } wrap
                ], Tail: null
                        }
                    },
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable pair, Value: Expr.List
                        {
                            Items: [
                    Expr.Call { Arguments: [Expr.Variable arg1, Expr.Variable back] } combine,
                    Expr.Call { Arguments: [Expr.Variable arg2, Expr.Variable front] } make
                ], Tail: null
                        }
                    },
                Expr.Call { Arguments: [Expr.Variable initial, Expr.Variable parts] } finish
            ]
                } || !BindOnce(
                    names,
                    baseValue,
                    first,
                    second,
                    pair
                ) || !IsNilExpression(init.Arguments[1])
                || captured != attachment.Name || arg1.Name != first.Name || arg2.Name != second.Name
                || back.Name != secondary || front.Name != primary || initial.Name != baseValue.Name || parts.Name != pair.Name
                || !TryResolveOrdinaryCallTarget(create, out var m0) || !TryResolveOrdinaryCallTarget(init, out var m1)
                || !TryResolveOrdinaryCallTarget(a, out var m2) || !TryResolveOrdinaryCallTarget(b, out var m3)
                || !TryResolveOrdinaryCallTarget(wrap, out var m4) || !TryResolveOrdinaryCallTarget(combine, out var m5)
                || !TryResolveOrdinaryCallTarget(make, out var m6) || !TryResolveOrdinaryCallTarget(finish, out var m7))
            {
                return null;
            }

            return previous =>
            {
                owner.EmitConstant(key.Value, 0);
                EmitEntryCall(new(
                    create,
                    m0,
                    [],
                    []
                ), previous);
                owner.EmitConstant(Nil.Value, 1);
                EmitEntryCall(new(
                    init,
                    m1,
                    [],
                    []
                ), CallLocation(create, previous));
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                owner.EmitConstant(left.Value, 0);
                EmitEntryCall(new(
                    a,
                    m2,
                    [],
                    []
                ), CallLocation(init, previous));
                Singleton(0);
                owner.EmitConstant(right.Value, 0);
                EmitEntryCall(new(
                    b,
                    m3,
                    [],
                    []
                ), CallLocation(a, previous));
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                EmitFrameInitialization(2, 3);
                EmitEntryCall(new(
                    wrap,
                    m4,
                    [],
                    []
                ), CallLocation(b, previous));
                Singleton(2);
                owner.MoveRegister(
                    YRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(YRegisterTag, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(2, 3);
                EmitEntryCall(new(
                    combine,
                    m5,
                    [],
                    []
                ), CallLocation(wrap, previous));
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, 2);
                owner.MoveToX0(XRegisterTag, 2);
                EmitEntryCall(new(
                    make,
                    m6,
                    [],
                    []
                ), CallLocation(combine, previous));
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                owner.MoveToX0(YRegisterTag, 0);
                EmitPreparedFrameTail(new(
                    finish,
                    m7,
                    [],
                    []
                ), CallLocation(make, previous), 2);
            };

            void Singleton(int slot)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(YRegisterTag, slot);
            }
        }
    }
}
