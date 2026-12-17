using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Delay the unused projection through both effects, retaining
        // the checked record itself. The nested update can still fail and
        // must not run before either effect. Keep each failure's operand.
        private bool TryEmitDeferredNestedUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable message, Erlang.Pattern.Variable replacement,
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved, Value: Expr.Match
                            {
                                Pattern: var pattern, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable request, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable source, Fields: [{ Value: Expr.Variable argument } change]
                                    } initial]
                                } submit
                            } match
                        },
                            Expr.Call { Arguments: [var code, Expr.Variable accepted] } observe,
                            Expr.Call notify,
                            Expr.RecordUpdate
                        {
                            Value: Expr.Variable root,
                            Fields: [{ Value: Expr.Variable retained } left,
                            {
                                Value: Expr.RecordUpdate
                                {
                                    Value: Expr.Variable original, Fields: [var update]
                                } nested
                            } right]
                        } result]
                    }
                }]
                || !ReadSingletonRecordPattern(
                    pattern,
                    out var tag,
                    out int width,
                    out int index,
                    out var projected
                )
                || projected is not Erlang.Pattern.Variable field
                || !DistinctBindings(
                    message,
                    replacement,
                    first,
                    second,
                    input,
                    saved,
                    field
                )
                || request.Name != message.Name || source.Name != input.Name || argument.Name != replacement.Name
                || change.Index != index || initial.Name != tag.Name || initial.Arity != width
                || result.Name != tag.Name || result.Arity != width || saved.Name != root.Name || saved.Name != accepted.Name
                || retained.Name != first.Name || original.Name != field.Name
                || left.Index <= 0 || left.Index >= index || right.Index != index
                || update.Index <= 0 || update.Index >= nested.Arity || !TryFoldSourceConstant(update.Value, out var literal)
                || !TryFoldSourceConstant(code, out var marker) || !MatchesVariables(
                    notify.Arguments,
                    first,
                    second,
                    saved
                )
                || !BindColumnCall(ref submit) || !BindColumnCall(ref observe) || !BindColumnCall(ref notify)
                || !HasCheckedRecordEdge(
                    function,
                    4,
                    tag.Name,
                    width
                ))
            {
                return false;
            }

            int badRecord = Label();
            int badMatch = Label();
            EmitFrameAllocation(5, 3, width + 1);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            EmitOwnedRecordUpdate(
                width,
                XRegisterTag,
                4,
                1,
                [(index, XRegisterTag, 1, null)]
            );
            var at = EmitBranchCall(submit, location);
            SaveOutgoingX(0, 0);
            EmitDetailRecordTest(
                0,
                width,
                tag,
                badMatch
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(marker, 0);
            at = EmitBranchCall(observe, at);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(notify, at);
            owner.EmitTuplePart(
                0,
                index,
                0,
                YRegisterTag
            );
            EmitDetailRecordTest(
                0,
                nested.Arity,
                Term.A(nested.Name),
                badRecord
            );
            EmitOwnedRecordHeap(width + nested.Arity + 2, 1);
            EmitOwnedRecordUpdate(
                nested.Arity,
                XRegisterTag,
                0,
                0,
                [(update.Index, 0, 0, literal)]
            );
            EmitStackRecordUpdate(
                width,
                0,
                false,
                (left.Index, YRegisterTag, 1, 0),
                (index, XRegisterTag, 0, TupleTypeBits)
            );
            owner.EmitFrameReturn(2);

            Mark(badRecord);
            if (nested.FailureSourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(nested.FailureSourceFile ?? location.File, nested.FailureSourceLine));
            }

            owner.Op(BadRecord, XRegisterTag, 0);
            EmitColumnMatchFailure(
                badMatch,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
