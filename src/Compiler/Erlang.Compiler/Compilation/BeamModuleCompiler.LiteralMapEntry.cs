using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LiteralMapColumn(Atom Key, Term? Expected, LiteralMapColumn[]? Nested);

        private static LiteralMapColumn[]? ReadLiteralMapColumns(MapPattern pattern)
        {
            var fields = new SortedDictionary<Atom, LiteralMapColumn>(MapKeyOrder);
            foreach (var field in pattern.Fields)
            {
                if (field.Key is not Expr.Literal { Value: Atom key } || fields.ContainsKey(key))
                {
                    return null;
                }
                if (field.Value is Erlang.Pattern.Literal { Value: Atom or Integer } expected)
                {
                    fields.Add(key, new(key, expected.Value, null));
                }
                else if (field.Value is MapPattern nested && ReadLiteralMapColumns(nested) is { } columns)
                {
                    fields.Add(key, new(key, null, columns));
                }
                else
                {
                    return null;
                }
            }

            return fields.Count > 0 ? fields.Values.ToArray() : null;
        }

        private static int LiteralMapWidth(LiteralMapColumn[] fields) =>
            fields.Length + fields.Max(field => field.Nested is null ? 0 : LiteralMapWidth(field.Nested));

        private void EmitLiteralMapColumns(
            LiteralMapColumn[] fields,
            int source,
            int available,
            int reject,
            bool preserveSource
        )
        {
            // Combine independent extractions as in beam_block. A case
            // selector may die in the extraction; an entry parameter must
            // remain available if a later test jumps to func_info.
            int next = available;
            var targets = new (Atom Key, int Tag, int Register)[fields.Length];
            for (int i = fields.Length - 1; i >= 0; i--)
            {
                int target = !preserveSource && i == fields.Length - 1 ? source : next++;
                targets[i] = (fields[i].Key, XRegisterTag, target);
            }
            EmitMapTest(source, reject);
            EmitKnownMapFields(
                XRegisterTag,
                source,
                reject,
                targets
            );
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].Nested is { } nested)
                {
                    EmitLiteralMapColumns(
                        nested,
                        targets[i].Register,
                        next,
                        reject,
                        false
                    );
                }
                else
                {
                    EmitColumnComparison(targets[i].Register, fields[i].Expected!, reject);
                }
            }
        }

        private bool TryEmitLiteralMapEntry(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Patterns: [var pattern], Guard: null, Body: var body }])
            {
                return false;
            }
            Erlang.Pattern.Variable? alias = null;
            if (pattern is AliasPattern pair && !TryReadPatternAlias(pair, out alias, out pattern))
            {
                return false;
            }
            if (pattern is not MapPattern map || ReadLiteralMapColumns(map) is not { } columns
                || LiteralMapWidth(columns) + 1 >= FirstReservedXRegister)
            {
                return false;
            }

            if (body is Expr.Sequence { Items: [Expr.Call { Arguments.Count: 0 } stop, Expr.Literal { Value: Atom result }] }
                && HasOrdinaryClosedTryTarget(stop) && ReturnsExpectedAtom(stop, result))
            {
                EmitLiteralMapColumns(
                    columns,
                    0,
                    1,
                    failure,
                    true
                );
                EmitPreparedTail(stop, location);

                return true;
            }

            if (alias is null || IsWildcard(alias) || body is not Expr.Case
                {
                    Value: Expr.Call { Arguments.Count: 0 } start,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                        Body: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable retained] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable returned
                    }
                    ]
                } || !DistinctBindings(alias, other) || other.Name != returned.Name
                || retained.Name != alias.Name || !HasOrdinaryClosedTryTarget(start))
            {
                return false;
            }

            int unchanged = Label();
            EmitLiteralMapColumns(
                columns,
                0,
                1,
                failure,
                true
            );
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            EmitBranchCall(start, location);
            owner.EmitAtomTest(0, accepted.Name, unchanged);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(unchanged);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
