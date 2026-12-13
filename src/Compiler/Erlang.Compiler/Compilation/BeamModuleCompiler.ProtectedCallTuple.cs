using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCaughtPreparedTupleCall(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Tuple tuple },
                                Expr.Catch { Operand: Expr.Call call }
                            ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause) || binding.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(binding.Name))
            {
                return false;
            }

            Expr[] arguments = call.Arguments.ToArray();
            int argument = -1;
            for (int index = 0; index < arguments.Length; index++)
            {
                if (arguments[index] is Expr.Variable variable && variable.Name == binding.Name)
                {
                    if (argument >= 0)
                    {
                        return false;
                    }

                    argument = index;
                }
            }

            if (argument < 0)
            {
                return false;
            }

            arguments[argument] = tuple;
            if (ReadEntryCall(call with { Arguments = arguments }, parameters, allowConstructedArgument: true) is not
                { Module: not null, ConstructedArgument: { IsTuple: true } prepared } producer
                || producer.Module == ErlangModuleNames.Module || prepared.Register != argument)
            {
                return false;
            }

            // The original tuple binding is outside the protected effect and
            // none of its inputs are overwritten before the outgoing copy.
            int live = Math.Max(EntryCallLiveCount(producer, parameters),
                prepared.Operands.Max(operand => operand.Source.GetValueOrDefault(-1)) + 1);
            int handler = Label();
            EmitFrameAllocation(live, 1, prepared.HeapWords);
            EmitEntryConstruction(prepared);
            EnterCatch(0, handler);
            EmitEntryCall(producer with { ConstructedArgument = null });
            EndCatch(0, handler);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitProtectedCallTuple(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Try
                    {
                        After: null,
                        Body: var body,
                        Clauses.Count: 0,
                        Catches:
                            [
                            {
                                Guard: null,
                                Patterns:
                                    [
                                        Pattern.Tuple
                                    {
                                        Items:
                                            [
                                                Pattern.Literal { Value: Atom kind },
                                                var reasonPattern,
                                                Pattern.Variable { Name: VariableScopeNames.Wildcard }
                                            ]
                                    }
                                    ],
                                Body: var fallback
                            }
                            ]
                    }
                } clause
                ]
                || !HasUnconditionalParameters(clause)
                || kind.Name is not (ErlangExceptionClasses.Error or ErlangExceptionClasses.Throw or ErlangExceptionClasses.Exit)
                || !AttributeLiteral.TryNormalizeConstant(fallback, out Term constant))
            {
                return false;
            }

            while (body is Expr.Block block)
            {
                body = block.Body;
            }

            if (body is Expr.Call consumer && reasonPattern is Pattern.Tuple reasonTuple
                && HasTupleTag(reasonTuple, out Atom reasonTag)
                && reasonTuple.Items.Skip(1).All(item => item is Pattern.Variable { Name: VariableScopeNames.Wildcard }))
            {
                return TryEmitPreparedTryCall(
                    clause,
                    consumer,
                    kind,
                    reasonTag,
                    reasonTuple.Items.Count,
                    constant
                );
            }

            if (reasonPattern is not Pattern.Literal { Value: Atom reason }
                || body is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Call call] })
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (ReadEntryCall(call, parameters) is not { Module: not null } producer
                || producer.Module == ErlangModuleNames.Module)
            {
                return false;
            }

            // The call consumes the incoming operands before the try succeeds.
            // Keep the landingpad operands in X and construct the success tuple after releasing the tag.
            int handler = Label();
            EmitFrameAllocation(EntryCallLiveCount(producer, parameters), 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitEntryCall(producer);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            EmitConstantCatchLanding(
                handler,
                kind,
                constant,
                unmatched =>
                {
                    owner.Op(ExactEqualTest, LabelTag, unmatched);
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(reason);
                }
            );

            return true;
        }

        private bool TryEmitPreparedTryCall(
            Clause clause,
            Expr.Call call,
            Atom kind,
            Atom reasonTag,
            int reasonArity,
            Term fallback
        )
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || clause.Patterns.Count >= FirstReservedXRegister || call.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(call, out string? module)
                || module is null or ErlangModuleNames.Module)
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>()
                .Select((variable, register) => (variable.Name, Register: register))
                .Where(input => input.Name != VariableScopeNames.Wildcard)
                .ToDictionary(input => input.Name, input => input.Register, StringComparer.Ordinal);
            if (ReadCallArgumentConstructions(
                call.Arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: inputs,
                isSelf: IsReceiverSelf
            ) is not { Loads.Count: 0, Moves.Count: 0 } plan)
            {
                return false;
            }

            // beam_ssa_opt:shrink_try hoists the non-throwing prefix. The
            // constructors and resolved self/0 cannot throw. The actual call
            // remains protected, with its source line and final argument moves.
            int handler = Label();
            EmitFrameAllocation(plan.Live, 1, plan.Constructions.Sum(item => item.HeapWords));
            EmitCallArgumentConstructions(
                plan,
                -1,
                heapChecked: true,
                afterConstruction: () =>
                {
                    owner.Op(TryEnter, YRegisterTag, 0);
                    owner.Operand(LabelTag, handler);
                }
            );
            MarkPlannedMapDefault(call, module);
            owner.EmitCallLine(call, location);
            Call(module, call.Function, call.Arguments.Count);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitConstantCatchLanding(
                handler,
                kind,
                fallback,
                unmatched => EmitDetailRecordTest(
                    1,
                    reasonArity,
                    reasonTag,
                    unmatched
                )
            );

            return true;
        }

        private void EmitConstantCatchLanding(
            int handler,
            Atom kind,
            Term constant,
            Action<int> testReason
        )
        {
            // beam_ssa_codegen:cg_try leaves class, reason and raw trace in
            // X0..X2 when neither test nor the constant fallback needs a call.
            int unmatched = Label();
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            testReason(unmatched);
            owner.EmitConstant(constant, 0);
            owner.EmitFrameReturn(1);

            Mark(unmatched);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
        }
    }
}
