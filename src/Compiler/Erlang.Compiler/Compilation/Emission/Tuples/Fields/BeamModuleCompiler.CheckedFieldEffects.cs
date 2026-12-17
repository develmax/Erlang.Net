using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_opt:filter_gc_deflocs/5 keeps a tuple live instead of
        // spilling several independent projected fields across calls. Each
        // match retains its own exceptional edge, in reverse layout order.
        private bool TryEmitCheckedFieldEffects(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } row])
            {
                return false;
            }

            if (row.Patterns is [Erlang.Pattern.Variable input, Erlang.Pattern.Variable argument])
            {
                return TryEmitRetainedFieldCheck(input, argument, sequence);
            }

            if (row.Patterns is not [var pattern] || ReadEventRecord(pattern) is not { } record
                || sequence.Items.Count < 4 || !TryFoldSourceConstant(sequence.Items[^1], out var result))
            {
                return false;
            }

            var steps = new List<(Expr.Match Check, Expr.Call Apply, int Field, Term Expected)>();
            var columns = new HashSet<int>();
            foreach (var expression in sequence.Items.SkipLast(1))
            {
                if (expression is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call { Arguments: [Expr.Variable item] } apply
                    } check
                    || !record.Fields.TryGetValue(item.Name, out int index) || !columns.Add(index)
                    || !BindActionCall(ref apply))
                {
                    return false;
                }

                steps.Add((check, apply, index, expected.Value));
            }

            var errors = new Stack<(int Label, Expr.Match Match, BeamSourceLocation Call)>();
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                failure
            );
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = location;
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                owner.EmitTuplePart(
                    0,
                    step.Field,
                    0,
                    i == 0 ? XRegisterTag : YRegisterTag
                );
                if (i == steps.Count - 1)
                {
                    EmitRangeTrim(1, 0);
                }

                at = EmitBranchCall(step.Apply, at);
                int reject = Label();
                owner.Op(ExactEqualTest, LabelTag, reject);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(step.Expected);
                errors.Push((reject, step.Check, at));
            }

            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(0);
            foreach (var error in errors)
            {
                EmitTaggedCallMatchFailure(
                    error.Match,
                    error.Label,
                    error.Call,
                    at
                );
                at = error.Match.SourceLine == 0 ? error.Call
                    : new BeamSourceLocation(error.Match.PreprocessorFile, error.Match.SourceLine);
            }

            return true;
        }

        private bool TryEmitRetainedFieldCheck(
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable argument,
            Expr.Sequence sequence
        )
        {
            if (sequence.Items is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Literal expected,
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Variable value, Expr.RecordAccess { Value: Expr.Variable original } field]
                    } apply
                } check,
                Expr.Variable saved]
                || !DistinctBindings(input, argument) || value.Name != argument.Name
                || original.Name != input.Name || saved.Name != input.Name
                || field.Index < 1 || field.Index >= field.Arity || !BindActionCall(ref apply))
            {
                return false;
            }

            // A body projection raises badrecord, whereas an entry
            // pattern retries the next clause or raises function_clause.
            int mismatch = Label();
            int invalid = Label();
            EmitDetailRecordTest(
                0,
                field.Arity,
                Term.A(field.Name),
                invalid
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(0, field.Index, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(apply, location);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            EmitTaggedCallMatchFailure(
                check,
                mismatch,
                at,
                at
            );
            Mark(invalid);
            var failedAt = check.SourceLine == 0 ? at : new BeamSourceLocation(check.PreprocessorFile, check.SourceLine);
            var projection = field.SourceLine == 0 ? at : new BeamSourceLocation(field.PreprocessorFile, field.SourceLine);
            if (projection != failedAt)
            {
                owner.EmitLine(projection);
            }

            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }
    }
}
