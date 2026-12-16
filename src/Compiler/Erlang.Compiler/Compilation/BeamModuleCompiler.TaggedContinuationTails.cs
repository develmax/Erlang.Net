using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedContinuationTails(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null } closure
                || function.Arity - closure.CaptureCount != 2
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable data] },
                            Erlang.Pattern.Variable continuation, ..
                        ],
                    Body: var body
                } first,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }, ..],
                    Body: var terminal
                } second
                ]
                || first.Patterns.Skip(2).Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([data, .. first.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()])
                || second.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || !HasUnconditionalParameters(second with { Patterns = second.Patterns.Skip(1).ToArray() })
                || !AttributeLiteral.TryNormalizeConstant(terminal, out var empty))
            {
                return false;
            }

            Expr.Apply apply;
            Expr.Call? invoke = null;
            Expr.Match? checkedResult = null;
            Atom? expected = null;
            if (closure is { CaptureCount: 0, GuardFailure: null }
                && body is Expr.List
                {
                    Items: [Expr.Variable head],
                    Tail: Expr.Apply { Function: Expr.Variable next, Arguments: [] } perform
                } && head.Name == data.Name && next.Name == continuation.Name)
            {
                apply = perform;
            }
            else if (closure is { CaptureCount: 1, GuardFailure: not null }
                && body is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom required }, Value: Expr.Call effect } check,
                        Expr.Apply { Function: Expr.Variable after, Arguments: [] } run
                    ]
                }
                && after.Name == continuation.Name
                && MatchesVariables(effect.Arguments, (Erlang.Pattern.Variable)first.Patterns[2], data)
                && TryResolveOrdinaryCallTarget(effect, out var target))
            {
                apply = run;
                invoke = effect with { Module = target };
                checkedResult = check;
                expected = required;
            }
            else
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int alternate = Label();
            int failure = invoke is null ? info : Label();
            int invalid = invoke is null ? 0 : Label();
            owner.Op(IsTuple, LabelTag, alternate);
            owner.Operand(XRegisterTag, 0);
            EmitProvenTupleTag(
                0,
                tag,
                2,
                failure
            );
            EmitFrameAllocation(function.Arity, 1);
            if (invoke is null)
            {
                // Keeping the tuple across the call sinks its projection
                // into the heap block that constructs the return list.
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                EmitFunctionValueCallOpcode(apply);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitSavedRecordField(0, 1, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            }
            else
            {
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(0, 1, 1);
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(invoke, location);
                owner.EmitAtomTest(0, expected!.Name, invalid);
                ReloadOutgoingY(0, 0);
                EmitFunctionValueCallOpcode(apply);
            }
            owner.EmitFrameReturn(1);
            Mark(alternate);
            owner.EmitAtomTest(0, stop.Name, failure);
            owner.EmitLiteralReturn(empty);

            if (checkedResult is not null)
            {
                Mark(failure);
                EmitClosureFailureCall(2);
                Mark(invalid);
                owner.EmitLine(new(checkedResult.PreprocessorFile ?? location.File, checkedResult.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }
    }
}
