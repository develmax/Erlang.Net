using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Tuple aliases passed intact do not keep a field live across
        // tests. Reuse one X register. Independent projections used by
        // the action can sink past every rejection edge.
        private bool TryEmitGuardedAliasForward(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity != 2 || function.Clauses.Count is not (1 or 2)
                || function.Clauses[0] is not
                {
                    Patterns: [var source, AliasPattern alias],
                    Body: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable pass] } invoke
                } row
                || !ReadEventState(alias, out var keep, out var fields) || IsWildcard(keep) || pass.Name != keep.Name
                || !IndependentVariables(fields, keep) || fields.Count == 0
                || ReadConjunctiveEntryTests(row with { Patterns = fields }) is not { Length: > 0 } tests
                || !BindActionCall(ref invoke))
            {
                return false;
            }

            var record = ReadEventRecord(source);
            int field = -1;
            if (record is not null)
            {
                if (record.Alias is not null || !record.Fields.TryGetValue(input.Name, out field)
                    || record.Fields.ContainsKey(keep.Name) || fields.Cast<Erlang.Pattern.Variable>().Any(v =>
                        !IsWildcard(v) && record.Fields.ContainsKey(v.Name)))
                {
                    return false;
                }
            }
            else if (source is not Erlang.Pattern.Variable root || IsWildcard(root)
                || root.Name != input.Name || !IndependentVariables(fields, keep, root))
            {
                return false;
            }

            (byte Opcode, int Register)[]? fallbackTests = null;
            Action? fallback = null;
            if (function.Clauses.Count == 2)
            {
                var alternative = function.Clauses[1];
                fallbackTests = ReadConjunctiveEntryTests(alternative);
                fallback = PlanInsertedTail(alternative);
                if (fallbackTests is null || fallback is null)
                {
                    return false;
                }
            }

            int reject = fallback is null ? failure : Label();
            if (record is not null)
            {
                EmitDetailRecordTest(
                    0,
                    record.Count,
                    record.Tag,
                    reject
                );
            }

            owner.EmitTupleCheck(1, fields.Count, reject);
            foreach (var test in tests)
            {
                owner.EmitTuplePart(1, test.Register, 2);
                EmitProjectionTest(test.Opcode, 2, reject);
            }

            if (record is not null)
            {
                owner.EmitTuplePart(0, field, 0);
            }

            EmitRegisterTailTarget(invoke, 2);
            if (fallback is not null)
            {
                Mark(reject);
                foreach (var test in fallbackTests!)
                {
                    EmitProjectionTest(test.Opcode, test.Register, failure);
                }

                fallback();
            }

            return true;
        }
    }
}
