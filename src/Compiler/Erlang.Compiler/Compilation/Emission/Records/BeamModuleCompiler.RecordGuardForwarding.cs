using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // On failure func_info must still see the entry register bank.
        // Sink the entire tail shuffle past independent, total guard tests.
        private bool TryEmitGuardedRecordForward(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Clauses is not [{ Body: Expr.Call call, Guard: { } guard } row]
                || ReadForwardParameters(row) is not { Shapes.Count: 0 } inputs
                || ReadForwardGuard(guard, inputs.Parameters) is not { } predicate
                || ReadEntryCall(call, inputs.Parameters) is not { Module: not null } tail)
            {
                return false;
            }

            var tests = FlattenForwardConjunction(predicate).ToArray();
            if (tests.Length < 2 || tests.Any(test => test is not ForwardGuard.Test)
                || !tests.Any(test => test is ForwardGuard.Test { Tag: not null })
                || !tests.Any(test => test is ForwardGuard.Test { Tag: null })
                || tests.Cast<ForwardGuard.Test>().Select(test => test.Register).Distinct().Count() != tests.Length)
            {
                return false;
            }

            foreach (var test in tests.Cast<ForwardGuard.Test>().OrderBy(test => test.Tag is null))
            {
                EmitForwardGuard(test, failure);
            }
            EmitRegisterTailCall(tail);

            return true;
        }

        // A successful field test can tail-call without a frame. Only the
        // fallback retains the entry value across a constructed argument.
        private bool TryEmitRecordFieldOrEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable record], Body: Expr.Call
                    {
                        Arguments: [Expr.RecordAccess { Value: Expr.Variable accessed } field]
                    } forward
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable value],
                    Body: Expr.Sequence { Items: [var step, Expr.Call final] }
                }]
                || IsWildcard(record) || IsWildcard(value)
                || owner.ReadRecordTest(guard) is not { Value: Expr.Variable tested } check
                || tested.Name != record.Name || accessed.Name != record.Name
                || field.Name != check.Name.Name || field.Arity != check.Arity
                || !BindColumnCall(ref forward) || DiscardedEffect(step) is not Expr.Call effect
                || ReadConstructedColumnCall(effect, new Dictionary<string, int>(),
                    new Dictionary<string, int> { [value.Name] = 0 }) is not { } setup
                || ReadEntryCall(final, [], [value.Name]) is not { SavedInputs.Count: > 0 } tail)
            {
                return false;
            }

            int fallback = Label();
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                check.Name,
                check.Arity
            );
            owner.EmitTuplePart(0, field.Index, 0);
            EmitRegisterTailTarget(forward, 1);
            Mark(fallback);
            EmitFrameAllocation(1, 1, setup.Words);
            SaveOutgoingX(0, 0);
            var at = EmitConstructedColumnCall(setup, location);
            EmitEntryCallArguments(tail);
            foreach (var move in tail.SavedInputs)
            {
                ReloadOutgoingY(move.Source, move.Destination);
            }
            EmitPreparedFrameTail(tail, at, 1);

            return true;
        }
    }
}
