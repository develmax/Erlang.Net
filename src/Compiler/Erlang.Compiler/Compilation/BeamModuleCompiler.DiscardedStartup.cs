using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDictionaryPairSetup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom existing }], Body: var already },
                        {
                            Guard: null, Patterns: [var any], Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.Call produce },
                                Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: Expr.Call prepare },
                                Expr.Call effect,
                                Expr.Tuple { Items: [Expr.Literal tag, Expr.Call invoke] }
                            ]
                            }
                        }
                        ]
                    }
                }
            ] || !owner.ResolvesErlangBif(lookup) || !AttributeLiteral.TryNormalizeConstant(already, out var result)
                || !IsEffectWildcard(any) || !DistinctBindings(left, right)
                || ReadEntryCall(produce, []) is not { } first || ReadEntryCall(prepare, []) is not { } second
                || ReadEntryCall(effect, []) is not { } third || !MatchesVariables(invoke.Arguments, left, right)
                || !TryResolveOrdinaryCallTarget(invoke, out var module))
            {
                return false;
            }

            int create = Label();
            owner.EmitDictionaryLookup(0, key.Value);
            owner.EmitAtomTest(0, existing.Name, create);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);
            Mark(create);
            EmitFrameAllocation(0, 2);
            EmitFrameInitialization(0, 2);
            EmitEntryCall(first);
            SaveOutgoingX(0, 1);
            var previous = CallLocation(produce, location);
            EmitEntryCall(second, previous);
            SaveOutgoingX(0, 0);
            previous = CallLocation(prepare, previous);
            EmitEntryCall(third, previous);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            EmitEntryCall(new EntryCall(
                invoke,
                module,
                [],
                []
            ), CallLocation(effect, previous));
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitDiscardedLookup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Case
                        {
                            Value: Expr.Call lookup,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Variable supplied] } initialize,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                    Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable a
                                                ]
                                        }], Body: Expr.Variable va
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                    Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Tuple
                                            {
                                                Items: [
                                                        Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable b
                                                    ]
                                            }
                                                ]
                                        }], Body: Expr.Variable vb
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                                    Erlang.Pattern.Literal { Value: Atom same }, Erlang.Pattern.Tuple
                                            {
                                                Items: [
                                                        Erlang.Pattern.Variable reason, Erlang.Pattern.Variable stack
                                                    ]
                                            }
                                                ]
                                        }],
                                        Body: Expr.Call
                                        {
                                            Arguments: [
                                                    Expr.Literal prefix, Expr.Variable value, Expr.Variable trace
                                                ]
                                        } invoke
                                    }
                                        ]
                                } nested
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable found], Body: Expr.Variable prior }
                            ]
                        },
                        Expr.Call sync, Expr.Call tail
                    ]
                    }
                }
            ] || !DistinctBindings(input, found) || found.Name != prior.Name || supplied.Name != input.Name
                || !DistinctBindings(input, a) || !DistinctBindings(input, b) || !DistinctBindings(input, reason, stack)
                || va.Name != a.Name || vb.Name != b.Name || !failure.Equals(same) || success.Equals(failure)
                || reason.Name != value.Name || stack.Name != trace.Name
                || !TryResolveOrdinaryCallTarget(initialize, out var module)
                || invoke is not { DynamicRemote: false, Module: ErlangModuleNames.Module, Function: ErlangRaiseBifNames.Raise }
                || ReadEntryCall(sync, []) is not { } barrier || tail.Arguments.Count != 0
                || !TryResolveOrdinaryCallTarget(tail, out var destination))
            {
                return false;
            }

            var test = ReadEntryCall(lookup, []);
            if (test is null && lookup is { Function: AutoImportNames.Whereis, Arguments: [Expr.Literal key] }
                && owner.ResolvesErlangBif(lookup))
            {
                test = new EntryCall(
                    lookup,
                    ErlangModuleNames.Module,
                    [],
                    [(0, key.Value)]
                );
            }
            if (test is null)
            {
                return false;
            }

            int error = Label();
            int resume = Label();
            int unmatched = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            EmitEntryCall(test);
            owner.EmitAtomTest(0, absent.Name, resume);
            ReloadOutgoingY(0, 0);
            EmitFrameInitialization(0, 1);
            var previous = EmitBranchCall(initialize with { Module = module }, CallLocation(lookup, location));
            EmitTupleArityGuard(0, 2, unmatched);
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, unmatched, new[] { (success, resume), (failure, error) }
                .OrderBy(pair => pair.Item1, AtomDispatchOrder));
            Mark(error);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, unmatched);
            owner.EmitTuplePart(1, 0, 0);
            owner.Op(ExactNotEqualTest, LabelTag, resume);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(accepted);
            owner.EmitTuplePart(1, 1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix.Value, 0);
            previous = EmitBranchCall(invoke, previous);
            Mark(resume);
            EmitEntryCall(barrier, previous);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                destination,
                [],
                []
            ), CallLocation(sync, previous), 1);
            Mark(unmatched);
            EmitCaseEnd(CaseSourceLocation(nested));

            return true;
        }

        private bool TryEmitCapturedReceiverSend(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, CaptureCount: 1, GuardFailure: null }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable receiver],
                        Body: Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Variable message } send
                    }
                ] || !DistinctBindings(input, receiver) || target.Name != receiver.Name || message.Name != input.Name)
            {
                return false;
            }

            EmitFrameAllocation(2, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var previous = location;
            owner.EmitArithmeticLine(send.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
