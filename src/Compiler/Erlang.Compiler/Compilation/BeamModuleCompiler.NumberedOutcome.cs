using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNumberedOutcomeLoop(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable index, Erlang.Pattern.Variable parent, Erlang.Pattern.Variable metadata, Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Variable input, Right: Expr.Literal { Value: Integer delta }
                            } step
                        },
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable prefix,
                                    Right: Expr.List { Items: [Expr.Variable ordinal], Tail: null }
                                } append, Expr.Variable forwarded, Expr.Variable initial
                            ]
                            } work,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                    Erlang.Pattern.Literal { Value: Atom done },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, Erlang.Pattern.Variable reason] },
                                    Erlang.Pattern.Variable first
                                ]
                                }], Body: Expr.Call reject
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                    Erlang.Pattern.Literal { Value: Atom same }, Erlang.Pattern.Variable result, Erlang.Pattern.Variable second
                                ]
                                }], Body: Expr.Call accept
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable pending], Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false
                                } recur
                            }
                            ]
                        }
                    ]
                    }
                }
            ] || input.Name != index.Name || delta.Value.Sign < 0 || prefix.Name != parent.Name || ordinal.Name != next.Name
                || forwarded.Name != parent.Name || initial.Name != state.Name || !done.Equals(same)
                || !DistinctBindings(
                    index,
                    parent,
                    metadata,
                    state,
                    next,
                    reason,
                    first
                )
                || !DistinctBindings(
                    index,
                    parent,
                    metadata,
                    state,
                    next,
                    result,
                    second
                )
                || !DistinctBindings(
                    index,
                    parent,
                    metadata,
                    state,
                    next,
                    pending
                )
                || !TryResolveOrdinaryCallTarget(work, out var module)
                || reject.Arguments is not [Expr.Literal a, ..] || accept.Arguments is not [Expr.Literal b, ..]
                || !MatchesVariables(
                    reject.Arguments.Skip(1).ToArray(),
                    parent,
                    metadata,
                    reason,
                    first
                )
                || !MatchesVariables(
                    accept.Arguments.Skip(1).ToArray(),
                    parent,
                    metadata,
                    result,
                    second
                )
                || !TryResolveOrdinaryCallTarget(reject, out var onReject)
                || !TryResolveOrdinaryCallTarget(accept, out var onAccept)
                || recur.Function != function.Name || !MatchesVariables(
                    recur.Arguments,
                    next,
                    parent,
                    metadata,
                    pending
                ))
            {
                return false;
            }

            bool seeded = false;
            bool nonnegative = HasOnlyLocalCalls(
                function,
                4,
                (_, call) =>
            {
                if (ReferenceEquals(call, recur))
                {
                    return true;
                }

                seeded = true;

                return call.Arguments[0] is Expr.Literal { Value: Integer seed } && seed.Value.Sign >= 0;
            }
            ) && seeded;

            int regular = Label();
            int retry = Label();
            var at = location;
            owner.EmitArithmeticLine(step.SourceLine, ref at);
            EmitCheckedArithmetic(step.Operator, 4);
            if (nonnegative)
            {
                owner.EmitTypedRegister(0, IntegerTypeBits, 0);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(4, 4, ConsHeapWords);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            ReloadOutgoingY(3, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(3, 1);
            EmitFrameInitialization(1, 2);
            at = EmitBranchCall(work with { Module = module }, at);
            owner.EmitRecordTest(
                retry,
                XRegisterTag,
                0,
                done,
                3
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitRecordTest(
                regular,
                XRegisterTag,
                1,
                inner,
                2
            );
            owner.EmitTuplePart(1, 1, 3);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.EmitConstant(a.Value, 0);
            EmitPreparedFrameTail(new EntryCall(
                reject,
                onReject,
                [],
                []
            ), at, 4);
            Mark(regular);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.EmitConstant(b.Value, 0);
            EmitPreparedFrameTail(new EntryCall(
                accept,
                onAccept,
                [],
                []
            ), at, 4);
            Mark(retry);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                recur,
                null,
                [],
                []
            ), at, 4);

            return true;
        }
    }
}
