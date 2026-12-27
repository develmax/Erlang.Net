using Erlang.Compiler;
using Microsoft.CodeAnalysis.CSharp;

namespace Erlang.Hybrid;

internal sealed class NativeEmitter(Dictionary<string, string> bindings)
{
    private const string Linq = "global::System.Linq.Enumerable.";
    private int counter;

    private static string Literal(Term term) => term switch
    {
        Integer n when n.Value >= long.MinValue && n.Value <= long.MaxValue => n.ToString(),
        Atom { Name: "true" or "false" } atom => atom.Name,
        Cons or Nil => SymbolDisplay.FormatLiteral(Term.Text(term), true),
        _ => throw new NotSupportedException("This literal requires an Erlang process.")
    };

    public string Emit(Expr expression) => $"checked({Write(expression, bindings)})";

    private string Write(Expr expression, Dictionary<string, string> scope)
    {
        string Read(Expr child) => Write(child, scope);
        switch (expression)
        {
            case Expr.Block block:
                return Read(block.Body);
            case Expr.Sequence sequence:
                return Sequence(sequence.Items, 0, scope);
            case Expr.Literal literal:
                return Literal(literal.Value);
            case Expr.Variable variable:
                var parts = variable.Name.Split('@');
                if (!scope.TryGetValue(parts[0], out var value) || parts.Skip(1).Any(p => !SyntaxFacts.IsValidIdentifier(p)))
                    throw new NotSupportedException($"Unbound variable {variable.Name}.");

                return value + string.Concat(parts.Skip(1).Select(p => ".@" + p));
            case Expr.Tuple tuple when tuple.Items.Count > 1:
                return "(" + string.Join(", ", tuple.Items.Select(Read)) + ")";
            case Expr.Unary { Operator: "-" or "+" or "not" } unary:
                return $"({(unary.Operator == "not" ? "!" : unary.Operator)}{Read(unary.Operand)})";
            case Expr.Binary binary:
                var op = binary.Operator switch
                {
                    "+" or "-" or "*" or ">" or "<" or ">=" => binary.Operator,
                    "=<" => "<=",
                    "div" => "/",
                    "rem" => "%",
                    "andalso" => "&&",
                    "orelse" => "||",
                    "=:=" or "=/=" => null,
                    _ => throw new NotSupportedException($"Unsupported CLR operator {binary.Operator}.")
                };
                if (op == null)
                    return (binary.Operator == "=/=" ? "!" : "") + $"global::Erlang.Inline.Same({Read(binary.Left)}, {Read(binary.Right)})";

                return $"({Read(binary.Left)} {op} {Read(binary.Right)})";
            case Expr.Call { Module: "lists", Function: "sum", Arguments: [Expr.ListComprehension { Items: [var selector] } pipeline] }:
                return Comprehension(
                    pipeline,
                    selector,
                    scope,
                    false
                );
            case Expr.Call { Module: "lists", Function: "sum", Arguments: [var list] }:
                return $"{Linq}Sum({Read(list)})";
            case Expr.Call { Module: null, Function: "length", Arguments: [var items] }:
                return $"{Linq}Count({Read(items)})";
            case Expr.Apply apply:
                return $"{Read(apply.Function)}({string.Join(", ", apply.Arguments.Select(Read))})";
            case Expr.ListComprehension { Items: [var body] } comprehension:
                return Comprehension(comprehension, body, scope);
            case Expr.Case choice:
                var arms = new List<string>();
                foreach (var clause in choice.Clauses)
                {
                    var local = new Dictionary<string, string>(scope);
                    var tests = new List<string>();
                    string pattern = Bind(clause.Patterns.Single(), local, tests);
                    if (clause.Guard != null)
                        tests.Add(Guard(clause.Guard, local));
                    string guard = tests.Count == 0 ? "" : " when " + string.Join(" && ", tests);
                    arms.Add($"{pattern}{guard} => {Write(clause.Body, local)}");
                }

                return $"({Read(choice.Value)}) switch {{ {string.Join(", ", arms)} }}";
            default:
                throw new NotSupportedException($"Cannot lower {expression.GetType().Name} to CLR. Use erl(context) for runtime execution.");
        }
    }

    private string Guard(Expr guard, Dictionary<string, string> scope)
    {
        if (guard is Expr.GuardAlternatives alternatives)
            return "(" + string.Join(" || ", alternatives.Items.Select(item => Guard(item, scope))) + ")";

        return $"global::Erlang.Inline.Guard(() => checked({Write(guard, scope)}))";
    }

    private string Bind(Pattern pattern, Dictionary<string, string> scope, List<string> tests)
    {
        switch (pattern)
        {
            case Pattern.Any or Pattern.Variable { Name: "_" }:
                return "_";
            case Pattern.Literal literal:
                return Literal(literal.Value);
            case Pattern.Variable variable:
                if (scope.TryGetValue(variable.Name, out var bound))
                {
                    var repeated = "__erl" + counter++;
                    tests.Add($"global::Erlang.Inline.Same({bound}, {repeated})");

                    return "var " + repeated;
                }

                return "var " + Fresh(variable.Name, scope);
            case Pattern.Tuple tuple when tuple.Items.Count >= 2:
                return "(" + string.Join(", ", tuple.Items.Select(p => Bind(p, scope, tests))) + ")";
            default:
                throw new NotSupportedException("Unsupported CLR pattern.");
        }
    }

    private string Fresh(string variable, Dictionary<string, string> scope)
    {
        var name = "__erl" + counter++;
        if (!scope.TryAdd(variable, name))
            throw new NotSupportedException($"Repeated binding {variable} requires an Erlang process.");

        return name;
    }

    private string Sequence(IReadOnlyList<Expr> expressions, int index, Dictionary<string, string> scope)
    {
        if (index == expressions.Count - 1)
            return Write(expressions[index], scope);
        if (expressions[index] is not Expr.Match { Pattern: Pattern.Variable variable } match)
            throw new NotSupportedException("Expected a variable binding before the final expression.");
        var local = new Dictionary<string, string>(scope);
        var name = Fresh(variable.Name, local);

        return $"global::Erlang.Inline.Let({Write(match.Value, scope)}, {name} => {Sequence(expressions, index + 1, local)})";
    }

    private string Expand(
        IReadOnlyList<ComprehensionQualifier> qualifiers,
        int index,
        Expr body,
        Dictionary<string, string> scope
    )
    {
        if (qualifiers[index] is not ComprehensionQualifier.Generator { Strict: false } generator)
            throw new NotSupportedException("Use an Erlang process for strict or binary generators.");
        var local = new Dictionary<string, string>(scope);
        string source = Write(generator.Source, scope);
        string item = "__erlItem" + counter++;
        var tests = new List<string>();
        string pattern = Bind(generator.Pattern, local, tests);
        while (++index < qualifiers.Count && qualifiers[index] is ComprehensionQualifier.Filter filter)
            tests.Add("(" + Write(filter.Expression, local) + ")");
        string predicate = tests.Count == 0 ? "" : " && " + string.Join(" && ", tests);
        string result = index == qualifiers.Count
            ? $"global::System.Linq.Enumerable.Repeat({Write(body, local)}, 1)"
            : Expand(
                qualifiers,
                index,
                body,
                local
            );

        return $"{Linq}SelectMany({source}, {item} => {{ if ({item} is {pattern}{predicate}) return {result}; return []; }})";
    }

    private string Comprehension(
        Expr.ListComprehension list,
        Expr body,
        Dictionary<string, string> scope,
        bool materialize = true
    )
    {
        if (list.Qualifiers.OfType<ComprehensionQualifier.Generator>().Count() > 1 ||
            list.Qualifiers.FirstOrDefault() is ComprehensionQualifier.Generator { Pattern: not Pattern.Variable })
        {
            var query = Expand(
                list.Qualifiers,
                0,
                body,
                scope
            );

            return materialize ? $"{Linq}ToList({query})" : $"{Linq}Sum({query})";
        }
        if (list.Qualifiers.FirstOrDefault() is not ComprehensionQualifier.Generator { Pattern: Pattern.Variable v, Strict: false } generator)
            throw new NotSupportedException("Expected a single named list generator.");
        string source = Write(generator.Source, scope);
        var local = new Dictionary<string, string>(scope);
        string item = Fresh(v.Name, local);
        var tests = new List<string>();
        foreach (var qualifier in list.Qualifiers.Skip(1))
        {
            if (qualifier is not ComprehensionQualifier.Filter filter)
                throw new NotSupportedException("Multiple generators require an Erlang process.");
            tests.Add("(" + Write(filter.Expression, local) + ")");
        }

        string predicate = tests.Count == 0 ? "true" : string.Join(" && ", tests);
        string method = materialize ? "Collect" : "Sum";

        return $"global::Erlang.Inline.{method}({source}, {item} => {predicate}, {item} => {Write(body, local)})";
    }
}
