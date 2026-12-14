using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCallValueAlternatives(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null } row] || !HasUnconditionalParameters(row))
                return false;

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (row.Body is Expr.Case
                {
                    Value: Expr.Call selector, Clauses: [
                    { Guard: null, Patterns: [var pattern], Body: var fixedResult },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable passthrough], Body: Expr.Variable returned }]
                }
                && !IsWildcard(passthrough) && returned.Name == passthrough.Name
                && !parameters.Any(argument => argument.Name == passthrough.Name)
                && ReadRetainedCompoundPattern(pattern) is { } tuple && TryFoldSourceConstant(fixedResult, out var replacement)
                && TryResolveOrdinaryCallTarget(selector, out _)
                && ReadEntryCall(selector, parameters.Select(p => p.Name).ToArray()) is { } call)
            {
                int keep = Label();
                EmitFrameAllocation(function.Arity, 0);
                EmitEntryCall(call);
                owner.Op(ExactEqualTest, LabelTag, keep);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(tuple);
                owner.EmitConstant(replacement, 0);
                owner.EmitFrameReturn(0);
                Mark(keep);
                owner.EmitFrameReturn(0);

                return true;
            }

            if (parameters.Length < 4 || parameters.Length >= FirstReservedXRegister
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable before, Value: Expr.Call initial },
                    Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom expected }, Value: Expr.Call change } check,
                    Expr.Match { Pattern: Erlang.Pattern.Variable after, Value: Expr.Call updated },
                    Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null } closure,
                        Expr.Binary { Operator: ErlangOperators.SubtractList, Left: Expr.Variable left, Right: Expr.Variable right } difference]
                    } consume]
                }
                || !DistinctBindings([.. parameters, before, after]) || !MatchesVariables(initial.Arguments, parameters[0])
                || !MatchesVariables(change.Arguments, parameters[..^1]) || !MatchesVariables(updated.Arguments, parameters[0])
                || left.Name != after.Name || right.Name != before.Name || !HasClosureInputs(closure, [.. parameters, before, after], parameters[^1])
                || !TryResolveOrdinaryCallTarget(initial, out _) || !TryResolveOrdinaryCallTarget(change, out _)
                || !TryResolveOrdinaryCallTarget(updated, out _) || !TryResolveOrdinaryCallTarget(consume, out _))
                return false;

            int failed = Label();
            int frame = parameters.Length;
            EmitFrameAllocation(frame, frame);
            for (int i = frame - 1; i >= 0; i--)
                SaveOutgoingX(i, frame - i - 1);

            var at = EmitBranchCall(initial, location);
            // The saved context must outlive the effect. Use the released
            // argument slot for the old value and carry the capture to the
            // last remaining free slot before shrinking the frame.
            ReloadOutgoingY(frame - 2, 1);
            ReloadOutgoingY(frame - 1, frame - 1);
            SaveOutgoingX(0, frame - 2);
            for (int i = 2; i < frame - 1; i++)
                ReloadOutgoingY(frame - i - 1, i);

            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                frame - 3
            );
            EmitRangeTrim(frame - 3, 3);
            owner.MoveRegister(
                XRegisterTag,
                frame - 1,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(change, at);
            var matchAt = check.SourceLine == 0 ? at : new BeamSourceLocation(check.PreprocessorFile, check.SourceLine);
            owner.EmitAtomTest(0, expected.Name, failed);
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(2, 3);
            at = EmitBranchCall(updated, at);
            owner.EmitClosureAllocation(1, 1, 1);
            var old = variables;
            try
            {
                variables = new Dictionary<string, int>(StringComparer.Ordinal) { [parameters[^1].Name] = 0 };
                EmitGeneralClosure(
                    closure,
                    heapChecked: true,
                    destination: 2,
                    destinationTag: YRegisterTag
                );
            }
            finally
            {
                variables = old;
            }

            ReloadOutgoingY(1, 1);
            EmitRangeTrim(2, 1);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            Call(ErlangModuleNames.Module, difference.Operator, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(consume, 1, at);
            Mark(failed);
            owner.EmitLine(matchAt);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
