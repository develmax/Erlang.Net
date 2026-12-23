namespace Erlang.Compiler;

public static class RecordExpressions
{
    public static Expr.Tuple Create(Expr.RecordConstruction record)
    {
        Expr SelectValue(RecordField field)
        {
            Expr? selected = record.Fields.FirstOrDefault(value => value.Name == field.Name)?.Value ?? record.Wildcard;
            if (selected is not null || record.SourceLine == 0)
            {
                return selected ?? field.Value;
            }

            return CopyDefault(field.Value);
        }

        // erl_expand_records copies default expressions at each construction
        // site. Explicit values and wildcard values keep their own locations.
        Expr CopyDefault(Expr value) => value switch
        {
            Expr.Call call => call with
            {
                SourceLine = record.SourceLine,
                PreprocessorFile = record.PreprocessorFile,
                Arguments = call.Arguments.Select(CopyDefault).ToArray()
            },
            Expr.Tuple tuple => tuple with { Items = tuple.Items.Select(CopyDefault).ToArray() },
            Expr.List list => list with
            {
                Items = list.Items.Select(CopyDefault).ToArray(),
                Tail = list.Tail is null ? null : CopyDefault(list.Tail)
            },
            Expr.Unary unary => unary with { SourceLine = record.SourceLine, Operand = CopyDefault(unary.Operand) },
            Expr.Binary binary => binary with
            {
                SourceLine = record.SourceLine,
                Left = CopyDefault(binary.Left),
                Right = CopyDefault(binary.Right)
            },
            Expr.Map map => map with
            {
                FailureSourceLine = record.SourceLine,
                FailureSourceFile = record.PreprocessorFile,
                Base = map.Base is null ? null : CopyDefault(map.Base),
                Fields = map.Fields.Select(item => item with { Key = CopyDefault(item.Key), Value = CopyDefault(item.Value) }).ToArray()
            },
            Expr.RecordConstruction nested => nested with
            {
                SourceLine = record.SourceLine,
                PreprocessorFile = record.PreprocessorFile,
                Fields = nested.Fields.Select(item => item with { Value = CopyDefault(item.Value) }).ToArray(),
                Wildcard = nested.Wildcard is null ? null : CopyDefault(nested.Wildcard)
            },
            _ => value
        };

        Expr tag = new Expr.Literal(Term.A(record.Definition.Name));

        return new Expr.Tuple(new[] { tag }.Concat(record.Definition.Fields.Select(SelectValue)).ToArray());
    }

    public static Pattern Pattern(Expr.RecordConstruction record) => new Erlang.Pattern.Tuple(new[] { (Erlang.Pattern)new Erlang.Pattern.Literal(Term.A(record.Definition.Name)) }.Concat(record.Definition.Fields.Select(field => ExpressionPattern.ToPattern(record.Fields.FirstOrDefault(value => value.Name == field.Name)?.Value ?? record.Wildcard ?? new Expr.Variable(VariableScopeNames.Wildcard)))).ToArray());

    public static TupleTerm Require(Term value, string name, int arity)
    {
        if (value is not TupleTerm tuple || tuple.Items.Count != arity || tuple.Items[0] is not Atom tag || tag.Name != name)
            throw new ErlangException(Term.Tuple(Term.A(RecordAtoms.BadRecord), value));

        return tuple;
    }

    public static Term Access(
        Term value,
        string name,
        int arity,
        int index
    ) => Require(value, name, arity).Items[index];

    public static Term Update(Term value, Expr.RecordUpdate expression, IReadOnlyList<Term> updates)
    {
        var tuple = Require(value, expression.Name, expression.Arity);
        var fields = tuple.Items.ToArray();
        for (int index = 0; index < expression.Fields.Count; index++)
            fields[expression.Fields[index].Index] = updates[index];

        return new TupleTerm(fields);
    }
}
