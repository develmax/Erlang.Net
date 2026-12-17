using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Tail calls with a forwarded record alias do not need a frame.
        // Constants obey exactly the same move-chain ordering as variables.
        private bool TryEmitRegisterProjectionTails(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 1 || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            if (function.Clauses is
                [
                { Guard: null, Body: Expr.Call immediate } literal,
                { Guard: null, Body: Expr.Sequence { Items: [Expr.Match, .., Expr.Call projected] } block } other
                ] && literal.Patterns.Count(p => p is Erlang.Pattern.Literal { Value: Atom }) == 1
                && literal.Patterns.All(p => p is Erlang.Pattern.Variable or Erlang.Pattern.Literal { Value: Atom })
                && DistinctBindings(literal.Patterns.OfType<Erlang.Pattern.Variable>().ToArray())
                && other.Patterns.All(p => p is Erlang.Pattern.Variable) && DistinctBindings(other.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                int column = Array.FindIndex(literal.Patterns.ToArray(), p => p is Erlang.Pattern.Literal);
                var parameters = literal.Patterns.Select(p => p is Erlang.Pattern.Variable v ? v.Name : VariableScopeNames.Wildcard).ToArray();
                if (ReadEntryCall(immediate, parameters) is not { } first
                    || first.Moves.Select(m => m.Source).Distinct().Count() != first.Moves.Count)
                {
                    return false;
                }

                var names = other.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToList();
                var fields = new List<(int Field, string Name)>();
                Expr.RecordAccess? check = null;
                foreach (var step in block.Items.SkipLast(1))
                {
                    if (step is not Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output,
                            Value: Expr.RecordAccess { Value: Expr.Variable source } field
                        }
                        || source.Name != names[column] || !DistinctBindings(output) || names.Contains(output.Name)
                        || fields.Any(f => f.Name == output.Name || f.Field == field.Index)
                        || field.Index <= 0 || field.Index >= field.Arity
                        || check is not null && (check.Name != field.Name || check.Arity != field.Arity))
                    {
                        return false;
                    }

                    check ??= field;
                    fields.Add((field.Index, output.Name));
                }

                if (check is null || names.Count + fields.Count > FirstReservedXRegister)
                {
                    return false;
                }

                // The last projection can overwrite the record only when the
                // whole input is dead. Earlier fields occupy fresh registers.
                var fetch = new List<(int Column, int Register)>();
                foreach (var field in fields.OrderBy(f => f.Field))
                {
                    int destination = names.Count;
                    if (fetch.Count + 1 == fields.Count)
                    {
                        destination = column;
                        names[column] = field.Name;
                    }
                    else
                    {
                        names.Add(field.Name);
                    }

                    fetch.Add((field.Field, destination));
                }

                if (ReadEntryCall(projected, names.ToArray()) is not { } second
                    || second.Moves.Select(m => m.Source).Distinct().Count() != second.Moves.Count)
                {
                    return false;
                }

                int next = Label();
                int invalid = Label();
                var atom = (Atom)((Erlang.Pattern.Literal)literal.Patterns[column]).Value;
                owner.EmitAtomTest(column, atom.Name, next);
                EmitRegisterTailCall(first);
                Mark(next);
                owner.EmitRecordTest(
                    invalid,
                    XRegisterTag,
                    column,
                    Term.A(check.Name),
                    check.Arity
                );
                foreach (var (field, register) in fetch)
                {
                    owner.EmitTuplePart(column, field, register);
                }
                EmitRegisterTailCall(second);
                EmitProjectionRecordError(check, column, invalid);

                return true;
            }

            if (function.Clauses is not [{ Guard: null, Body: Expr.Call primary } start, ..]
                || function.Clauses.Count > 2 || ReadEventRecord(start.Patterns[0]) is not { Alias: { } alias, Fields.Count: 0 } record
                || start.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Literal { Value: Atom })
                || function.Arity > 2 || function.Clauses.Count != function.Arity
                || ReadEntryCall(primary, [alias.Name]) is not { Moves.Count: 0 } plan
                || primary.Arguments is not [Expr.Variable basis, ..] || basis.Name != alias.Name)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            if (function.Arity == 1)
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    record.Tag,
                    record.Count
                );
                EmitRegisterTailCall(plan);

                return true;
            }

            if (function.Clauses[1] is not
                {
                    Patterns: [var again, Erlang.Pattern.Variable number],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var guard,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater,
                            Left: Expr.Variable bounded,
                            Right: Expr.Literal { Value: Integer bound }
                        }
                    },
                    Body: Expr.Call alternate
                }
                || ReadEventRecord(again) is not { Alias: { } value, Fields.Count: 0 } same
                || same.Count != record.Count || !same.Tag.Equals(record.Tag) || !DistinctBindings(value, number)
                || !IsDirectStateBif(guard, AutoImportNames.IsInteger, number.Name) || bounded.Name != number.Name
                || ReadEntryCall(alternate, [value.Name, number.Name]) is not { Moves.Count: 0 } alternative)
            {
                return false;
            }

            int numeric = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                record.Tag,
                record.Count
            );
            owner.EmitAtomTest(1, ((Atom)((Erlang.Pattern.Literal)start.Patterns[1]).Value).Name, numeric);
            EmitRegisterTailCall(plan);
            Mark(numeric);
            owner.Op(IsInteger, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(new Integer(bound.Value + 1));
            EmitRegisterTailCall(alternative);

            return true;
        }

        private void EmitProjectionRecordError(Expr.RecordAccess field, int register, int invalid)
        {
            Mark(invalid);
            if (field.SourceLine > 0)
            {
                owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
            }

            owner.Op(BadRecord, XRegisterTag, register);
        }
    }
}
