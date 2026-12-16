using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDeferredTupleListClosure(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable prepared,
                                Value: Expr.List
                                {
                                    Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable tupleInput] }],
                                    Tail: Expr.Call { Arguments: [var firstKey, Expr.Variable firstInput] } collect
                                }
                            },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable result,
                                Value: Expr.Call { Arguments: [Expr.Variable list] } consume
                            },
                                Expr.Case
                            {
                                Value: Expr.Call { Arguments: [var secondKey, Expr.Variable secondInput] } select,
                                Clauses:
                                    [
                                    { Guard: null, Patterns: [Pattern.Literal absent], Body: Expr.Variable unchanged },
                                    {
                                        Guard: null, Patterns: [Pattern.Variable found], Body: Expr.Sequence
                                        {
                                            Items:
                                                [
                                                    Expr.Match
                                                {
                                                    Pattern: Pattern.Variable captured, Value: Expr.If
                                                    {
                                                        Clauses:
                                                            [
                                                            { Guard: Expr.Call guard, Body: Expr.Variable accepted },
                                                            {
                                                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                                                Body: var fallback
                                                            }
                                                            ]
                                                    }
                                                },
                                                    Expr.List
                                                {
                                                    Items: [Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback] } invoke],
                                                    Tail: Expr.Variable previousResult
                                                }
                                                ]
                                        }
                                    }
                                    ]
                            }
                            ]
                    }
                }
                ]
                || !DistinctBindings(
                    input,
                    prepared,
                    result,
                    found,
                    captured
                )
                || input.Name != tupleInput.Name || input.Name != firstInput.Name || input.Name != secondInput.Name
                || list.Name != prepared.Name || unchanged.Name != result.Name || previousResult.Name != result.Name
                || accepted.Name != found.Name
                || ReadForwardGuard(guard, [found.Name]) is not ForwardGuard.Test { Opcode: IsList } checkList
                || !AttributeLiteral.TryNormalizeConstant(firstKey, out Term firstValue)
                || !AttributeLiteral.TryNormalizeConstant(secondKey, out Term secondValue)
                || !AttributeLiteral.TryNormalizeConstant(fallback, out Term defaultValue)
                || !TryResolveOrdinaryCallTarget(collect, out string? collectModule)
                || !TryResolveOrdinaryCallTarget(consume, out string? consumeModule)
                || !TryResolveOrdinaryCallTarget(select, out string? selectModule)
                || !TryResolveOrdinaryCallTarget(invoke, out string? invokeModule)
                || callback.Clauses.Any(clause => clause.Patterns.Count != 0))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [input.Name] = Nil.Value,
                [prepared.Name] = Nil.Value,
                [result.Name] = Nil.Value,
                [found.Name] = Nil.Value,
                [captured.Name] = Nil.Value
            };
            if (ClosureCaptures.Capture(callback, bindings) is not { Count: 1 } captures
                || !captures.ContainsKey(captured.Name))
            {
                return false;
            }

            const int slot = 0;
            const int frame = 1;
            int present = Label();
            int useDefault = Label();
            int create = Label();

            EmitFrameAllocation(1, frame);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                slot
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(firstValue, 0);
            var previous = location;
            EmitCall(collect, collectModule);
            EmitHeap(3 + ConsHeapWords);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, slot);
            PutCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitCall(consume, consumeModule);
            owner.MoveRegister(
                YRegisterTag,
                slot,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                slot
            );
            owner.EmitConstant(secondValue, 0);
            EmitCall(select, selectModule);
            owner.Op(ExactEqualTest, LabelTag, present);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(absent.Value);
            owner.MoveToX0(YRegisterTag, slot);
            owner.EmitFrameReturn(frame);

            Mark(present);
            EmitForwardGuard(checkList, useDefault);
            JumpTo(create);
            Mark(useDefault);
            owner.EmitConstant(defaultValue, 0);
            Mark(create);
            owner.EmitClosureAllocation(1, 1, 1);
            EmitGeneralClosure(
                callback,
                heapChecked: true,
                captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal) { [captured.Name] = 0 }
            );
            EmitCall(invoke, invokeModule);
            EmitHeap(ConsHeapWords);
            PutCons(
                XRegisterTag,
                0,
                YRegisterTag,
                slot
            );
            owner.EmitFrameReturn(frame);

            return true;

            void EmitCall(Expr.Call call, string? module)
            {
                owner.EmitCallLine(call, previous);
                Call(module, call.Function, call.Arguments.Count);
                previous = CallLocation(call, previous);
            }

            void EmitHeap(int words)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, words);
                owner.Operand(BeamWire.UnsignedTag, 1);
            }

            void PutCons(
                int headTag,
                int head,
                int tailTag,
                int tail
            )
            {
                owner.Op(PutList, headTag, head);
                owner.Operand(tailTag, tail);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
