using Erlang;
using Erlang.Compiler;
using Microsoft.CodeAnalysis.CSharp;

internal sealed class ScalarEmitter
{
    public Dictionary<string, string> Parameters { get; } = new();
    public Dictionary<(string, int), Microsoft.CodeAnalysis.IMethodSymbol> Functions { get; set; } = new();
    public string Target { get; set; } = "";
    private int variable;

    public (string Pattern, Dictionary<string, string> Scope, List<string> Tests) Bind(IReadOnlyList<Pattern> patterns, Dictionary<string, string>? captured = null, Dictionary<string, string>? fallback = null)
    {
        var locals = captured is null ? new Dictionary<string, string>() : new Dictionary<string, string>(captured);
        var tests = new List<string>();

        string Visit(Pattern pattern)
        {
            switch (pattern)
            {
                case Pattern.Variable { Name: "_" }:
                case Pattern.Any:
                    return "_";
                case Pattern.Variable v:
                    var name = "__v" + variable++;
                    if (!locals.TryAdd(v.Name, name))
                        tests.Add($"__Same({locals[v.Name]}, {name})");

                    return "var " + name;
                case Pattern.Literal literal:
                    return Literal(literal.Value);
                case Pattern.Tuple tuple when tuple.Items.Count >= 2:
                    return "(" + string.Join(", ", tuple.Items.Select(Visit)) + ")";
                case MapPattern map:
                    var fields = map.Fields.Select(field =>
                    {
                        if (field.Key is not Expr.Literal { Value: Atom key })
                            throw new NotSupportedException("Use atom property keys");

                        return "@" + ListGenerator.Pascal(key.Name) + ": " + Visit(field.Value);
                    });

                    return "{ " + string.Join(", ", fields) + " }";
                default:
                    throw new NotSupportedException($"Unsupported pattern {pattern.GetType().Name}");
            }
        }

        var text = patterns.Count == 1 ? Visit(patterns[0]) : "(" + string.Join(", ", patterns.Select(Visit)) + ")";
        foreach (var parameter in fallback ?? Parameters)
            locals.TryAdd(parameter.Key, parameter.Value);

        return (text, locals, tests);
    }

    public string Apply(Expr callback, params string[] items)
    {
        if (callback is Expr.FunctionReference reference &&
            reference.Arity == items.Length && Functions.TryGetValue((reference.Name, reference.Arity), out var method))
            return "@" + method.Name + "(" + string.Join(", ", items) + ")";
        if (callback is not Expr.Fun fun)
            throw new NotSupportedException("Expected anonymous fun or declared local fun reference");
        if (fun.SelfName != null)
            throw new NotSupportedException("Named recursive fun is not supported");

        return Switch(
            fun.Clauses,
            items,
            Parameters,
            false
        );
    }

    private string Switch(
        IReadOnlyList<Clause> clauses,
        string[] items,
        Dictionary<string, string> outer,
        bool isCase
    )
    {
        var arms = new List<string>();
        var covered = false;
        foreach (var clause in clauses)
        {
            if (clause.Patterns.Count != items.Length)
                throw new NotSupportedException("Incorrect fun arity");
            var (pattern, scope, tests) = Bind(clause.Patterns, isCase ? outer : null);
            if (clause.Guard != null)
                tests.Add(Guard(clause.Guard, scope));
            var guard = tests.Count == 0 ? "" : " when " + string.Join(" && ", tests);
            arms.Add($"{pattern}{guard} => {Expression(clause.Body, scope)}");
            covered |= tests.Count == 0 && clause.Patterns.All(p => p is Pattern.Variable or Pattern.Any);
        }
        if (!covered)
            arms.Add(isCase
                ? "_ => throw new global::System.InvalidOperationException(\"case_clause\")"
                : "_ => throw new global::System.InvalidOperationException(\"function_clause\")");

        return "(" + string.Join(", ", items) + ") switch { " + string.Join(", ", arms) + " }";
    }

    public string Guard(Expr guard, Dictionary<string, string> scope)
    {
        if (guard is Expr.GuardAlternatives alternatives)
            return "(" + string.Join(" || ", alternatives.Items.Select(item => Guard(item, scope))) + ")";
        var code = Expression(guard, scope);

        return Arithmetic(guard) ? $"__Guard(() => checked({code}))" : code;
    }

    private static bool Arithmetic(Expr expr) => expr switch
    {
        Expr.Binary { Operator: "+" or "-" or "*" or "div" or "rem" } => true,
        Expr.Binary binary => Arithmetic(binary.Left) || Arithmetic(binary.Right),
        Expr.Unary unary => unary.Operator == "-" || Arithmetic(unary.Operand),
        _ => false
    };

    public string Expression(Expr expr, Dictionary<string, string>? scope = null)
    {
        string Read(Expr e) => Expression(e, scope);
        switch (expr)
        {
            case Expr.Variable v when (scope ?? Parameters).TryGetValue(v.Name, out var name):
                return name;
            case Expr.Literal literal:
                return Literal(literal.Value);
            case Expr.Tuple tuple when tuple.Items.Count >= 2:
                return "(" + string.Join(", ", tuple.Items.Select(Read)) + ")";
            case Expr.Unary { Operator: "-" or "+" or "not" } unary:
                return "(" + (unary.Operator == "not" ? "!" : unary.Operator) + Read(unary.Operand) + ")";
            case Expr.Binary binary:
                var left = Read(binary.Left);
                var right = Read(binary.Right);
                if (binary.Operator is "=:=" or "=/=")
                    return (binary.Operator == "=:=" ? "" : "!") + $"__Same({left}, {right})";
                var op = binary.Operator switch
                {
                    "+" or "-" or "*" or ">" or "<" or ">=" => binary.Operator,
                    "=<" => "<=",
                    "div" => "/",
                    "rem" => "%",
                    "andalso" => "&&",
                    "orelse" => "||",
                    _ => throw new NotSupportedException($"Unsupported operator {binary.Operator}")
                };

                return $"({left} {op} {right})";
            case Expr.GuardAlternatives alternatives:
                return "(" + string.Join(" || ", alternatives.Items.Select(Read)) + ")";
            case Expr.Case choice:
                return "(" + Switch(
                    choice.Clauses,
                    [Read(choice.Value)],
                    scope ?? Parameters,
                    true
                ) + ")";
            case Expr.Map { Base: null } map:
                var fields = map.Fields.Select(field =>
                {
                    if (field.Exact || field.Key is not Expr.Literal { Value: Atom key })
                        throw new NotSupportedException("Use atom => value for object initializers");

                    return "@" + ListGenerator.Pascal(key.Name) + " = " + Read(field.Value);
                });

                return $"new {Target} {{ " + string.Join(", ", fields) + " }";
            case Expr.Call { Module: null } local when Functions.TryGetValue((local.Function, local.Arguments.Count), out var method):
                return "@" + method.Name + "(" + string.Join(", ", local.Arguments.Select(Read)) + ")";
            case Expr.Call call:
                throw new NotSupportedException($"Unsupported call {call.Function}/{call.Arguments.Count}");
            default:
                throw new NotSupportedException($"Unsupported expression {expr.GetType().Name}");
        }
    }

    private static string Literal(Term value) => value switch
    {
        Integer number when number.Value >= long.MinValue && number.Value <= long.MaxValue => number.ToString(),
        Atom { Name: "true" or "false" } atom => atom.Name,
        Cons or Nil => SymbolDisplay.FormatLiteral(Term.Text(value), true),
        _ => throw new NotSupportedException($"Unsupported literal {value}")
    };
}
