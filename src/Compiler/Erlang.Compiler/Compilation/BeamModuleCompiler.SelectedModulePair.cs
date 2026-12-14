using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSelectedModulePair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable options], Guard: null,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable actual] } get,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable parameters
                        ]
                            }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                Erlang.Pattern.Variable selected, Erlang.Pattern.Variable resolved
                            ]
                                    }, Value: Expr.Call { Arguments: [Expr.Variable request] } select
                                } match, var success
                        ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable data
                        ]
                            }], Body: Expr.Call forward
                        }
                    ]
                    } choice
                }] || actual.Name != options.Name || request.Name != parameters.Name
                || !DistinctBindings(
                    input,
                    options,
                    parameters,
                    selected,
                    resolved
                )
                || !DistinctBindings(
                    input,
                    options,
                    receiver,
                    data
                )
                || !TryResolveOrdinaryCallTarget(get, out _) || !TryResolveOrdinaryCallTarget(select, out _)
                || ReadAppliedMember(
                    forward,
                    receiver,
                    input,
                    data
                ) is not { } member)
            {
                return false;
            }

            Action lower;
            int frame;
            if (success is Expr.Call call && ReadAppliedMember(
                call,
                selected,
                input,
                resolved
            ) is { } simple)
            {
                frame = 1;
                lower = () =>
                {
                    Split();
                    Apply(call, simple, 1);
                };
            }
            else if (success is Expr.Case
            {
                Value: Expr.Call prepare, Clauses: [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom good }, Erlang.Pattern.Variable result
                    ]
                    }], Body: Expr.Call use
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom bad }, Erlang.Pattern.Literal cause
                    ]
                    }], Body: Expr.Call { Arguments: [Expr.Literal reason] } reject
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable same }
                ]
            } && error.Name == same.Name && !good.Equals(bad)
                && DistinctBindings(
                    input,
                    options,
                    parameters,
                    selected,
                    resolved,
                    result
                )
                && DistinctBindings(
                    input,
                    options,
                    parameters,
                    selected,
                    resolved,
                    error
                )
                && ReadAppliedMember(prepare, selected, input) is { } lookup
                && ReadAppliedMember(
                    use,
                    selected,
                    result,
                    resolved
                ) is { } action
                && (TryResolveOrdinaryCallTarget(reject, out _)
                    || IsControlTransfer(reject.Function, 1) && owner.ResolvesErlangBif(reject)))
            {
                frame = 3;
                lower = () =>
                {
                    int done = Label();
                    int failed = Label();
                    int ok = Label();
                    SaveAppliedPair();
                    ReloadOutgoingY(1, 1);
                    owner.EmitConstant(lookup, 2);
                    ReloadOutgoingY(2, 0);
                    owner.InitStackSlot(2);
                    owner.EmitCallLine(prepare, location);
                    owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
                    owner.EmitTupleCheck(0, 2, done);
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitTuplePart(0, 1, 2);
                    owner.EmitMembershipSelect(
                        1,
                        done,
                        new[] { (good, ok), (bad, failed) }
                        .OrderBy(pair => pair.Item1, AtomDispatchOrder).Select(pair => ((Term)pair.Item1, pair.Item2))
                    );
                    Mark(ok);
                    ReloadOutgoingY(0, 1);
                    owner.EmitConstant(action, 3);
                    owner.MoveToX0(XRegisterTag, 2);
                    ReloadOutgoingY(1, 2);
                    EmitAppliedTail(use, 2, 3);
                    Mark(failed);
                    EmitColumnComparison(2, cause.Value, done);
                    owner.EmitConstant(reason.Value, 0);
                    EmitBranchTail(reject, 3, location);
                    Mark(done);
                    owner.EmitFrameReturn(3);
                };
            }
            else
            {
                return false;
            }

            int plain = Label();
            int wrong = Label();
            int invalid = Label();
            EmitFrameAllocation(2, frame);
            EmitFrameInitialization(0, frame - 1);

            SaveOutgoingX(0, frame - 1);
            owner.MoveToX0(XRegisterTag, 1);
            var previous = EmitBranchCall(get, location);
            owner.EmitTupleCheck(0, 2, invalid);
            Split();
            owner.EmitAtomTest(1, key.Name, plain);
            EmitBranchCall(select, previous);
            owner.EmitTupleCheck(0, 2, wrong);
            lower();
            Mark(plain);
            Apply(forward, member, frame);
            EmitColumnMatchFailure(
                wrong,
                match,
                XRegisterTag,
                0
            );
            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;

            void Split()
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
            }

            void Apply(Expr.Call invocation, Atom name, int size)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(name, 3);
                ReloadOutgoingY(size - 1, 0);
                EmitAppliedTail(invocation, 2, size);
            }
        }

        private void SaveAppliedPair()
        {
            for (int i = 0; i < 2; i++)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, i);
                owner.Operand(YRegisterTag, 1 - i);
            }
        }
    }
}
