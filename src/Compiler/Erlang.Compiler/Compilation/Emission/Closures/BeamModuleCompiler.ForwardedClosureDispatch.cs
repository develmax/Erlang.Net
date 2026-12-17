using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ForwardedClosureDispatch(
            Expr.Apply Direct,
            Expr.Call Enter,
            Term Key,
            Term Setting,
            Expr.Call Prepare,
            Atom Selected,
            Expr.Call Forward,
            Expr.Call Restore,
            HashSet<Term> Modes
        );

        private ForwardedClosureDispatch? ReadForwardedClosureDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [
                {
                    Guard: { } pid, Patterns: [
                            Erlang.Pattern.Variable id, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable immediate
                        ],
                    Body: Expr.Apply { Function: Expr.Variable direct, Arguments: [Expr.Variable passed] } invoke
                },
                {
                    Guard: { } list, Patterns: [
                            Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable callback
                        ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable previous, Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.ProcessFlag, Arguments: [var key, var setting]
                            } enter
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Call prepare, Clauses: [var a, var b]
                            }
                        },
                            Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.ProcessFlag, Arguments: [var option, Expr.Variable saved]
                        } restore,
                            Expr.Variable final
                        ]
                    }
                }]
                || !IndependentVariables([unused], id, immediate) || !DistinctBindings(id, immediate)
                || !IsUnaryEntryTest(pid, AutoImportNames.IsPid, id) || !IsUnaryEntryTest(list, AutoImportNames.IsList, input)
                || direct.Name != immediate.Name || passed.Name != id.Name
                || !DistinctBindings(
                    input,
                    mode,
                    callback,
                    previous,
                    result
                )
                || previous.Name != saved.Name || final.Name != result.Name
                || !owner.ResolvesErlangBif(enter) || !owner.ResolvesErlangBif(restore)
                || !TryFoldSourceConstant(key, out var flag) || !TryFoldSourceConstant(setting, out var value)
                || !TryFoldSourceConstant(option, out var again) || !flag.Equals(again)
                || !MatchesVariables(prepare.Arguments, input)
                || ReadProjectedPairArm(
                    a,
                    input,
                    mode,
                    callback,
                    previous,
                    result
                ) is not { Width: 2, Body: Expr.Call forward } yes
                || ReadProjectedPairArm(
                    b,
                    input,
                    mode,
                    callback,
                    previous,
                    result
                ) is not { Identity: true } no
                || IsWildcard(yes.Item) || !MatchesVariables(
                    forward.Arguments,
                    yes.Item,
                    mode,
                    callback
                )
                || !HasOrdinaryClosedTryTarget(forward) || !ReturnsProjectedPairs(prepare, yes.Tag, no.Tag))
            {
                return null;
            }

            var modes = new HashSet<Term>();
            bool proven = HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
            {
                if (ReadGuardedClosureTransfer(caller) is not
                    { Tests: [IsPid, IsList] or [IsList, IsPid], Constants: [var constant] } transfer
                    || !ReferenceEquals(transfer.Target, call) || transfer.Closure.Clauses.Any(row => row.Patterns.Count != 1))
                {
                    return false;
                }

                modes.Add(constant);

                return true;
            }
            );

            return proven ? new(
                invoke,
                enter,
                flag,
                value,
                prepare,
                yes.Tag,
                forward,
                restore,
                modes
            ) : null;
        }

        private void EmitForwardedUnaryFun(Expr.Apply apply)
        {
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTypedRegister(1, FunTypeBits);
        }

        private bool TryEmitForwardedClosureDispatch(FunctionDefinition function)
        {
            if (owner.receiveScratchRegisters is not null || !CanEmitClosedTryTuple(function)
                || function.IsInlineFailure || function.Arity != 3)
            {
                return false;
            }

            if (ReadForwardedClosureDispatch(function) is not { } plan)
            {
                return TryEmitForwardedClosureCleanup(function);
            }

            int deferred = Label();
            int returned = Label();
            int restore = Label();
            owner.Op(IsPid, LabelTag, deferred);
            owner.EmitTypedRegister(0, PidTypeBits | ProperListTypeBits);
            EmitFrameAllocation(3, 0);
            EmitForwardedUnaryFun(plan.Direct);
            owner.EmitFrameReturn(0);
            Mark(deferred);
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(plan.Setting, 1);
            owner.EmitConstant(plan.Key, 0);
            var at = EmitBranchCall(plan.Enter with
            {
                Module = ErlangModuleNames.Module
            }, location);
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(plan.Prepare, at);
            owner.EmitTuplePart(0, 0, 1);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(1, plan.Selected.Name, returned);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            EmitFrameInitialization(0, 3);
            EmitBranchCall(plan.Forward, at);
            SaveOutgoingX(0, 2);
            JumpTo(restore);
            Mark(returned);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            Mark(restore);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            owner.EmitConstant(plan.Key, 0);
            EmitBranchCall(plan.Restore with
            {
                Module = ErlangModuleNames.Module
            }, default);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitForwardedClosureCleanup(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable direct, Erlang.Pattern.Literal { Value: Atom first }, Erlang.Pattern.Variable immediate
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Apply
                            {
                                Function: Expr.Variable fn, Arguments: [Expr.Variable argument]
                            } invoke
                        },
                        Expr.Call finish,
                        Expr.Variable returned
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Atom second }, Erlang.Pattern.Variable callback
                    ],
                    Body: Expr.Case { Value: Expr.Call check, Clauses: [var a, var b] } decision
                }]
                || first.Equals(second) || !DistinctBindings(direct, immediate, result)
                || !DistinctBindings(input, callback) || fn.Name != immediate.Name || argument.Name != direct.Name
                || returned.Name != result.Name || !MatchesVariables(finish.Arguments, direct)
                || !HasOrdinaryClosedTryTarget(finish) || !MatchesVariables(check.Arguments, input)
                || !HasOrdinaryClosedTryTarget(check)
                || ReadProjectedPairArm(a, input, callback) is not
                {
                    Width: 2, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call effect,
                        Expr.Call { Arguments: [Expr.Variable original, Expr.Literal mode, Expr.Variable closure] } resume
                    ]
                    }
                } yes
                || ReadProjectedPairArm(b, input, callback) is not
                {
                    Width: 2, Body: Expr.Sequence { Items: [Expr.Call close, Expr.Variable saved] }
                } no
                || no.Tag.Equals(yes.Tag) || !no.Preserves(saved)
                || !HasOrdinaryClosedTryTarget(close) || !MatchesVariables(close.Arguments, input)
                || IsWildcard(yes.Item) || !MatchesVariables(effect.Arguments, yes.Item) || !HasOrdinaryClosedTryTarget(effect)
                || resume.Function != function.Name || !HasOrdinaryClosedTryTarget(resume)
                || input.Name != original.Name || callback.Name != closure.Name || !first.Equals(mode.Value))
            {
                return false;
            }

            // Both argument facts are inherited from the dispatcher's
            // guarded entry. A back edge changes only the literal mode.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
                {
                    if (ReferenceEquals(call, resume))
                    {
                        return true;
                    }

                    if (ReadForwardedClosureDispatch(caller) is not { } source || !ReferenceEquals(source.Forward, call)
                        || source.Modes.Any(key => !first.Equals(key) && !second.Equals(key)))
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) || !seeded)
            {
                return false;
            }

            int directCall = Label();
            int process = Label();
            int cleanup = Label();
            int invalid = Label();
            owner.EmitAtomTest(1, second.Name, directCall);
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            var at = EmitBranchCall(check, location);
            SaveOutgoingX(0, 0);
            owner.EmitTupleCheck(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 0);
            EmitLiteralBranches(
                0,
                invalid,
                (yes.Tag, process),
                (no.Tag, cleanup)
            );
            Mark(process);
            EmitSavedTuplePart(
                0,
                1,
                XRegisterTag,
                0
            );
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(effect, at);
            owner.EmitConstant(first, 1);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(resume, 2, at);
            Mark(cleanup);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            Retain(close);
            Mark(directCall);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            EmitForwardedUnaryFun(invoke);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            Retain(finish);
            Mark(invalid);
            if (CaseSourceLocation(decision) is { } failureAt)
            {
                owner.EmitLine(failureAt);
            }

            owner.Op(CaseEnd, YRegisterTag, 0);

            return true;

            void Retain(Expr.Call action)
            {
                EmitBranchCall(action, default);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }
        }
    }
}
