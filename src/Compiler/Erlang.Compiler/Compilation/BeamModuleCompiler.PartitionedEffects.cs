using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Preserve the result register on the singleton success edge.
        // A local tail call that raises is outside the return continuation.
        private bool TryEmitAcceptedLocalRejection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call request, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                            Body: Expr.Literal { Value: Atom returned }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable other],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable input] }]
                            } reject
                        }]
                    }
                } clause]
                || clause.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([other, .. clause.Patterns.Cast<Erlang.Pattern.Variable>()])
                || !accepted.Equals(returned) || input.Name != other.Name || !HasOrdinaryClosedTryTarget(reject)
                || localFunctions[(reject.Function, 1)].Clauses is not [
                    {
                        Guard: null, Body: Expr.Call
                        {
                            Function: AutoImportNames.Throw or AutoImportNames.Error or AutoImportNames.Exit,
                            Arguments.Count: 1
                        } raise
                    }]
                || !owner.ResolvesErlangBif(raise))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Erlang.Pattern.Variable>().Select(v => v.Name).ToArray();
            int self = Array.FindIndex(request.Arguments.ToArray(), e => e is Expr.Call call && IsReceiverSelf(call));
            if (self >= 0 && self < inputs.Length || ReadEntryCall(request, inputs, preparedOperand: self) is not { } plan)
            {
                return false;
            }

            int failure = Label();
            EmitFrameAllocation(function.Arity, 0);
            if (self >= 0)
            {
                EmitReceiverSelf(self);
            }

            EmitEntryCall(plan);
            EmitColumnComparison(0, accepted, failure);
            owner.EmitFrameReturn(0);
            Mark(failure);
            EmitOwnedRecordHeap(3, 1);
            EmitResultWrapper(tag, XRegisterTag, 0);
            EmitProtectedProjectionTail(reject, 0, CallLocation(request, location));

            return true;
        }

        // A local producer returns a fixed-width tuple. Partition its
        // projections in source order between immediate arguments and
        // values that cross calls. Keep the source alive to its last read.
        private bool TryEmitPartitionedTupleEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Tuple result, Value: Expr.Call producer },
                            Expr.Call, Expr.Call, .., var terminal]
                    } sequence
                } clause]
                || !HasOrdinaryClosedTryTarget(producer) || !HasFixedTupleCallResult(producer, result.Items.Count)
                || clause.Patterns.Concat(result.Items).Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(clause.Patterns.Concat(result.Items).Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(producer.Arguments, clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryFoldSourceConstant(terminal, out var final))
            {
                return false;
            }

            var effects = new List<Expr.Call>();
            foreach (var expression in sequence.Items.Skip(1).SkipLast(1))
            {
                if (expression is not Expr.Call call || !BindColumnCall(ref call))
                {
                    return false;
                }

                effects.Add(call);
            }

            var fields = result.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            int immediate = effects[0].Arguments.Count;
            int kept = fields.Length - immediate;
            if (immediate < 1 || immediate >= FirstReservedXRegister || kept < 1 || kept >= FirstReservedXRegister
                || !MatchesVariables(effects.SelectMany(effect => effect.Arguments).ToArray(), fields))
            {
                return false;
            }

            EmitFrameAllocation(function.Arity, kept);
            EmitFrameInitialization(0, kept);
            var previous = EmitBranchCall(producer, location);
            for (int i = 0; i < immediate; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
            }

            for (int i = 0; i < kept; i++)
            {
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    immediate + i,
                    i
                );
            }

            for (int i = 0; i < immediate; i++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    i + 1,
                    XRegisterTag,
                    i
                );
            }

            previous = EmitBranchCall(effects[0], previous);
            foreach (var effect in effects.Skip(1))
            {
                int consumed = effect.Arguments.Count;
                if (consumed != 0)
                {
                    for (int i = consumed - 1; i >= 0; i--)
                    {
                        ReloadOutgoingY(i, i);
                    }

                    kept -= consumed;
                    EmitRangeTrim(consumed, kept);
                }

                previous = EmitBranchCall(effect, previous);
            }

            owner.EmitConstant(final, 0);
            owner.EmitFrameReturn(kept);

            return true;
        }
    }
}
