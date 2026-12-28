using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using L = DirectOtpLibraryNames;
using K = DirectOtpCompilerNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private DirectOtpValue ProjectMap(object[] expression)
    {
        if (iteration is not null || expression is not [T.Comprehension or L.Comprehension, _, object[] body, var filters]
            || P.Each(filters).ToArray() is not [object[] generator, .. var qualifiers]
            || generator is not [L.MapGenerator, var site, object[] pattern, object[] source]
            || pattern is not [T.ExactField, _, object[] key, object[] value] || source is not [N.Variable, _, _]
            || key is not [N.Variable, _, string first] || first == N.Ignored || variables.ContainsKey(first))
            throw Unsupported(expression);
        bool map = expression[0] is L.Comprehension;
        int free = DirectOtpTraversalGraph.Variables(body)
            .Concat(qualifiers.SelectMany(DirectOtpTraversalGraph.Variables))
            .Where(variables.ContainsKey).Distinct(StringComparer.Ordinal).Count();
        string second = value switch
        {
            [N.Variable, _, string entry] => entry,
            [N.Tuple, _, var tuple] when !map
                && P.Each(tuple).ToArray() is [object[] tag, object[] bound]
                && tag is [N.Literal, _, string] && bound is [N.Variable, _, string binding] => binding,
            _ => throw Unsupported(value)
        };
        if (first == second || second == N.Ignored || variables.ContainsKey(second))
            throw Unsupported(expression);
        if (map && (body is not [N.Field, _, _, _] || qualifiers.Length != 1))
            throw Unsupported(body);
        if (map)
            calls.Add(L.MapBuild);
        calls.Add(T.ErrorCall);
        string iterator = Fresh();
        string selected = Fresh();
        string item = Fresh();
        var input = Value(source);
        int line = SourceLine(site);
        string cursor = emitter.Atom(K.IterationEnd);
        var outer = variables;
        variables = new Dictionary<string, DirectOtpValue>(outer, StringComparer.Ordinal);
        var clauses = new List<string>();
        var matcher = new DirectOtpPattern(
            emitter,
            variables,
            clauses,
            Fresh,
            true,
            true,
            true
        );
        matcher.Pattern(key, item + ".Items[0]");
        matcher.Pattern(value, item + ".Items[1]");


        string Next(string function, string argument)
        {
            string call = graph.External(K.Internal, function, 1);
            calls.Add(call);
            imports.Add(call);

            return code.Render(new DirectOtpValue(
                "await context.Runtime.Modules.Call",
                new DirectOtpValue("context"),
                new DirectOtpValue(emitter.Atom(K.Internal)),
                new DirectOtpValue(emitter.Atom(function)),
                new DirectOtpValue("[" + argument + "]")
            ));
        }

        code.Line("Term " + iterator + " = " + Next(K.Iterator, code.Render(input)) + ";");
        code.Line("if (" + iterator + " is Nil)");
        code.Begin();
        code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), " + code.Render(input) + "));");
        code.End();
        code.Line("var " + selected + (map ? " = new List<KeyValuePair<Term, Term>>();" : " = new List<Term>();"));
        code.Line("using (" + Frame(line) + ".Enter(context))");
        code.Begin();
        iteration = (emitter.Atom(ProjectionIdentity()), free + 1);
        code.Line("while (" + iterator + " is not Atom { Name: " + cursor + " })");
        code.Begin();
        code.Line("await context.ChargeAsync(1);");
        code.Line("if (" + iterator + " is Cons)");
        code.Begin();
        code.Line(iterator + " = " + Next(K.Refill, iterator) + ";");
        code.Line("continue;");
        code.End();
        code.Line("if (" + iterator + " is not TupleTerm { Items.Count: 3 } " + item + ")");
        code.Begin();
        code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), " + iterator + "));");
        code.End();
        code.Line(iterator + " = " + item + ".Items[2];");
        if (map)
        {
            code.Line("if (" + Guard(qualifiers[0]) + ")");
            code.Begin();
            code.Line(selected + ".Add(new(" + code.Render(Value(body[2])) + ", " + code.Render(Value(body[3])) + "));");
            code.End();
        }
        else if (graph.Compiler && !graph.Data && clauses.Count == 0 && qualifiers is [object[] nested]
            && nested is [T.Generator, _, _, _])
        {
            SuccessorPairs(
                body,
                nested,
                first,
                second,
                selected
            );
        }
        else
        {
            clauses.AddRange(qualifiers.Select(Guard));
            if (clauses.Count > 0)
            {
                code.Line("if (" + code.JoinConditions(clauses, "&&") + ")");
                code.Begin();
            }
            code.Line(selected + ".Add(" + code.Render(Value(body)) + ");");
            if (clauses.Count > 0)
                code.End();
        }
        code.End();
        code.End();
        variables = outer;
        iteration = null;

        return new((map ? "new MapTerm(" : "Cons.From(") + selected + ")");
    }
}
