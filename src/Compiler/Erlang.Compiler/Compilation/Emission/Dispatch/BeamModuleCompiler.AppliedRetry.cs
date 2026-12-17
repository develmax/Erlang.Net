using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAppliedRetry(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable input,
                        Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable unused
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: Expr.Call prepare },
                        Expr.Case
                        {
                            Value: Expr.Call apply, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable result
                            ]
                                }], Body: Expr.Tuple { Items: [Expr.Literal same, Expr.Variable value] }
                            },
                            var left, var right,
                            { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Call recur }
                        ]
                        }
                    ]
                    }
                },
                { Guard: null, Patterns: [var nil, .., Erlang.Pattern.Variable last], Body: Expr.Variable returned } end
            ] || !IsEmptyListPattern(nil) || !IndependentVariables(end.Patterns.Skip(1)) || last.Name != returned.Name
                || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second,
                    input,
                    receiver,
                    local,
                    result
                )
                || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second,
                    input,
                    receiver,
                    local,
                    error
                )
                || !IndependentVariables(
                    [unused],
                    head,
                    tail,
                    first,
                    second,
                    input,
                    receiver,
                    local,
                    result
                )
                || !IndependentVariables(
                    [unused],
                    head,
                    tail,
                    first,
                    second,
                    input,
                    receiver,
                    local,
                    error
                )
                || !MatchesVariables(prepare.Arguments, input) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || ReadAppliedMember(
                    apply,
                    receiver,
                    head,
                    first,
                    second,
                    local
                ) is not { } member
                || !success.Equals(same.Value) || result.Name != value.Name
                || ReadEcho(left) is not { } x || ReadEcho(right) is not { } y
                || !x.Tag.Equals(y.Tag) || x.Key.Equals(y.Key) || x.Tag.Equals(success)
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || !MatchesVariables(
                    recur.Arguments,
                    tail,
                    first,
                    second,
                    input,
                    receiver,
                    error
                ))
            {
                return false;
            }

            int empty = Label();
            int again = Label();
            int ok = Label();
            int nested = Label();
            int high = Label();
            int low = Label();
            var pair = new[] { x, y }.OrderBy(item => item.Key, AtomDispatchOrder).ToArray();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(5, 6);
            for (int i = 4; i >= 1; i--)
            {
                SaveOutgoingX(i, 6 - i);
            }

            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 3);
            var previous = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(2, 4);
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(5, 1);
            owner.EmitConstant(member, 5);
            ReloadOutgoingY(1, 0);
            owner.InitStackSlot(1);
            owner.EmitCallLine(apply, previous);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 4);
            owner.EmitTupleCheck(0, 2, again);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitMembershipSelect(
                1,
                again,
                new[] { (success, ok), (x.Tag, nested) }
                .OrderBy(item => item.Item1, AtomDispatchOrder).Select(item => ((Term)item.Item1, item.Item2))
            );
            Mark(ok);
            owner.EmitFrameReturn(6);
            Mark(nested);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitAtomSelection(
                1,
                again,
                pair[0].Key.Name,
                low,
                pair[1].Key.Name,
                high
            );
            Mark(high);
            owner.EmitConstant(pair[1].Value, 0);
            owner.EmitFrameReturn(6);
            Mark(low);
            owner.EmitConstant(pair[0].Value, 0);
            owner.EmitFrameReturn(6);
            Mark(again);
            for (int i = 4; i >= 1; i--)
            {
                ReloadOutgoingY(6 - i, i);
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                5
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(recur, 6, location);
            Mark(empty);
            EmitProjectionTest(IsNil, 0, failure);
            owner.MoveToX0(XRegisterTag, 5);
            owner.instructions.WriteByte(Return);

            return true;

            (Atom Tag, Atom Key, Term Value)? ReadEcho(Clause row)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal { Value: Atom key }
                ]
                        }]
                    } || !TryFoldSourceConstant(row.Body, out var literal) || !Term.Tuple(tag, key).Equals(literal))
                {
                    return null;
                }

                return (tag, key, literal);
            }
        }
    }
}
