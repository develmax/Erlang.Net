using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The original argument must still be in X0 on the closure
        // failure edge. Only successful unpacking needs the captures.
        private bool TryEmitCapturedPairEffectRow(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, CaptureCount: 2, EntryPatternFailure: true, GuardFailure: not null }
                || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null
                || function.Clauses is not [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                        Erlang.Pattern.Variable retained, Erlang.Pattern.Variable immediate],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable value] },
                                Value: Expr.Call project
                            },
                        var discarded,
                        Expr.Tuple { Items: [Expr.Variable result, Expr.Variable name] }
                    ]
                        }
                    }]
                || !DistinctBindings(
                    key,
                    a,
                    b,
                    retained,
                    immediate,
                    item,
                    value
                )
                || !MatchesVariables(
                    project.Arguments,
                    immediate,
                    a,
                    b
                )
                || !HasOrdinaryClosedTryTarget(project) || !HasFixedTupleResult([project], 2)
                || DiscardedEffect(discarded) is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable source, Expr.Variable field, var suffix]
                } effect
                || source.Name != retained.Name || field.Name != item.Name
                || !TryFoldSourceConstant(suffix, out var option) || !BindActionCall(ref effect)
                || result.Name != value.Name || name.Name != key.Name)
            {
                return false;
            }

            int fail = Label();
            owner.EmitTupleCheck(0, 3, fail);
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 2);
            SaveRequestField(0, 0, 1);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            var at = EmitBranchCall(project, location);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 0);
            owner.EmitConstant(option, 2);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            EmitBranchCall(effect, at);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(fail);
            EmitClosureFailureCall(1);

            return true;
        }
    }
}
