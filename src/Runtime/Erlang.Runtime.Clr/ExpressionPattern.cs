namespace Erlang.Compiler;

internal static class ExpressionPattern
{
    public static Pattern ToPattern(Expr e) => e switch
    {
        NativeRecordExpression { Operation: NativeRecordOperation.Construct } record => new NativeRecordPattern(
            record.Module,
            record.Name,
            record.Caller,
            record.External,
            record.Fields.Select(field => new NativeRecordPatternField(field.Name, ToPattern(field.Value))).ToArray()
        ),
        Expr.RecordConstruction record => RecordExpressions.Pattern(record),
        Expr.Match match => new AliasPattern(match.Pattern, ToPattern(match.Value)),
        Expr.Binary { Operator: ErlangOperators.Append } prefix => PrefixPattern(prefix),
        Expr.Bits bits => BitPattern.FromExpression(bits),
        Expr.Map { Base: null } m when m.Fields.All(f => f.Exact) => new MapPattern(m.Fields.Select(f => new MapPatternField(f.Key, ToPattern(f.Value))).ToArray()),
        Expr.Literal l => new Pattern.Literal(l.Value),
        Expr.Variable v => new Pattern.Variable(v.Name),
        Expr.Tuple t => new Pattern.Tuple(t.Items.Select(ToPattern).ToArray()),
        Expr.List l => new Pattern.List(l.Items.Select(ToPattern).ToArray(), l.Tail is null ? null : ToPattern(l.Tail)),
        Expr.Unary or Expr.Binary when PatternArithmetic.TryFold(e) is { } folded => folded,
        _ => throw new CompileException(CompilerDiagnosticCodes.InvalidPattern, ParserDiagnostics.InvalidPattern, 0)
    };

    private static Pattern PrefixPattern(Expr.Binary prefix)
    {
        var items = new List<Pattern>();
        if (!PrefixItems(prefix.Left, items))
            throw new CompileException(CompilerDiagnosticCodes.InvalidPattern, ParserDiagnostics.InvalidPattern, 0);
        var suffix = ToPattern(prefix.Right);

        if (items.Count == 0)
        {
            return suffix;
        }

        return new Pattern.List(items, suffix);
    }

    private static bool PrefixItems(Expr expression, List<Pattern> items)
    {
        if (expression is Expr.Literal literal)
        {
            Term value = literal.Value;
            while (value is Cons { Head: Integer } cell)
            {
                items.Add(new Pattern.Literal(cell.Head));
                value = cell.Tail;
            }

            return value is Nil;
        }
        if (expression is not Expr.List list)
            return false;
        foreach (var item in list.Items)
        {
            if (item is not Expr.Literal { Value: Integer } integer)
                return false;
            items.Add(new Pattern.Literal(integer.Value));
        }

        return list.Tail is null || PrefixItems(list.Tail, items);
    }
}
