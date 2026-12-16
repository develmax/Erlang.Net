using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDirectCallbackInputs(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (recursiveClosure is { CaptureCount: 1, SelfName: null, GuardFailure: null } && function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable state, Erlang.Pattern.Variable fun],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable rest] },
                            Value: Expr.Apply
                            {
                                Function: Expr.Variable target,
                                Arguments: [Expr.Call { Function: AutoImportNames.Get, DynamicRemote: false } lookup, Expr.Variable acc]
                            } apply
                        },
                    Expr.Call effect, Expr.Variable returned]
                    }
                }] && DistinctBindings(
                    key,
                    state,
                    fun,
                    value,
                    rest
                ) && fun.Name == target.Name && state.Name == acc.Name
                && rest.Name == returned.Name && MatchesVariables(lookup.Arguments, key) && owner.ResolvesErlangBif(lookup)
                && MatchesVariables(effect.Arguments, key, value) && TryResolveOrdinaryCallTarget(effect, out _))
            {
                int bad = Label();
                EmitFrameAllocation(3, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, 1);
                owner.EmitDictionaryLookup(0);
                var at = location;
                owner.EmitArithmeticLine(apply.SourceLine, ref at);
                owner.Op(CallFun, BeamWire.UnsignedTag, 2);
                SaveOutgoingX(0, 0);
                EmitTupleArityGuard(0, 2, bad);
                owner.EmitTuplePart(0, 0, 1);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                EmitBranchCall(effect, at);
                owner.EmitTuplePart(
                    0,
                    1,
                    0,
                    YRegisterTag
                );
                owner.EmitFrameReturn(1);
                Mark(bad);
                owner.EmitLine(at);
                owner.Op(BadMatch, XRegisterTag, 0);

                return true;
            }

            if (recursiveClosure is not null || !owner.UsesAutomaticCoreInlining || function.Arity < 2
                || function.Arity >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses.Count: > 1 } callback, Expr.Variable data] } call
                } row] || !HasUnconditionalParameters(row) || !TryResolveOrdinaryCallTarget(call, out _))
                return false;

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters) || data.Name != parameters[0].Name || !HasClosureInputs(callback, parameters, parameters))
                return false;

            // The closure consumes the whole input vector. Keep the first
            // parameter alive until the closure has been installed in x1.
            var inputs = parameters.Select((p, i) => (p.Name, Index: i)).ToDictionary(item => item.Name, item => item.Index);
            owner.EmitClosureAllocation(inputs.Count, function.Arity, 1);
            EmitGeneralClosure(
                callback,
                heapChecked: true,
                destination: 1,
                captureRegisters: inputs
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(call, location);

            return true;
        }
    }
}
