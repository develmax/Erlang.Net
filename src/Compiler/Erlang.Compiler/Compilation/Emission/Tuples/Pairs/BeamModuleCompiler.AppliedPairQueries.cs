using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAppliedPairQueries(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable address, .., Erlang.Pattern.Variable options, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable data
                        ]
                            }, Value: Expr.Call select
                        } match, var continuation
                    ]
                    }
                } row
            ] || function.Arity is not (3 or 4) || !HasUnconditionalParameters(row)
                || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), receiver, data])
                || !MatchesVariables(select.Arguments, options, address) || !TryResolveOrdinaryCallTarget(select, out _))
            {
                return false;
            }

            if (row.Patterns.Count == 3 && continuation is Expr.Call tail
                && ReadFixedApply(tail) is (Expr.Variable target, Expr.Literal { Value: Atom method },
                    [Expr.Variable first, Expr.Variable second, Expr.Call prepare])
                && receiver.Name == target.Name && address.Name == first.Name && data.Name == second.Name
                && MatchesVariables(prepare.Arguments, context) && TryResolveOrdinaryCallTarget(prepare, out _))
            {
                int wrong = Label();
                EmitFrameAllocation(3, 3);
                owner.InitStackSlot(0);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(0, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var previous = EmitBranchCall(select, location);
                SaveOutgoingX(0, 0);
                owner.EmitTupleCheck(0, 2, wrong);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 2);
                previous = EmitBranchCall(prepare, previous);
                owner.EmitTuplePart(
                    0,
                    0,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    0,
                    1,
                    2,
                    YRegisterTag
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(method, 4);
                ReloadOutgoingY(1, 0);
                owner.EmitCallLine(tail, previous);
                owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 2);
                EmitColumnMatchFailure(
                    wrong,
                    match,
                    XRegisterTag,
                    0
                );

                return true;
            }

            if (row.Patterns.Count != 4 || row.Patterns[1] is not Erlang.Pattern.Variable arg
                || continuation is not Expr.Case
                {
                    Value: Expr.Call query, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable lhs
                    ]
                        }], Body: Expr.Case
                        {
                            Value: Expr.Call convert, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable rhs
                        ]
                                }], Body: Expr.Call { Arguments: [_, _, _, _, _, var extra] } finish
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable failure], Body: Expr.Variable unchanged }
                    ]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable same }
                ]
                } || !DistinctBindings(
                    address,
                    arg,
                    options,
                    context,
                    receiver,
                    data,
                    error
                )
                || !DistinctBindings(
                    address,
                    arg,
                    options,
                    context,
                    receiver,
                    data,
                    lhs,
                    rhs
                )
                || !DistinctBindings(
                    address,
                    arg,
                    options,
                    context,
                    receiver,
                    data,
                    lhs,
                    failure
                )
                || error.Name != same.Name || failure.Name != unchanged.Name
                || ReadAppliedMember(
                    query,
                    receiver,
                    address,
                    context
                ) is not { } get
                || ReadAppliedMember(convert, receiver, arg) is not { } resolve
                || !MatchesVariables(
                    finish.Arguments.Take(5).ToArray(),
                    lhs,
                    rhs,
                    data,
                    context,
                    receiver
                )
                || !TryFoldSourceConstant(extra, out var seed) || !HasOrdinaryClosedTryTarget(finish))
            {
                return false;
            }

            int done = Label();
            int reject = Label();
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(select, location);
            owner.EmitTupleCheck(0, 2, reject);
            SaveAppliedPair();
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(get, 3);
            ReloadOutgoingY(4, 0);
            owner.InitStackSlot(4);
            owner.EmitCallLine(query, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            SaveOutgoingX(0, 4);
            owner.EmitRecordTest(
                done,
                XRegisterTag,
                0,
                key,
                2
            );
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(resolve, 2);
            ReloadOutgoingY(3, 0);
            owner.InitStackSlot(3);
            owner.EmitCallLine(convert, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            owner.EmitRecordTest(
                done,
                XRegisterTag,
                0,
                accepted,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(
                4,
                1,
                0,
                YRegisterTag
            );
            ReloadOutgoingY(1, 4);
            ReloadOutgoingY(2, 3);
            owner.EmitConstant(seed, 5);
            ReloadOutgoingY(0, 2);
            EmitBranchTail(finish, 5, location);
            Mark(done);
            owner.EmitFrameReturn(5);
            EmitColumnMatchFailure(
                reject,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
