using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using K = DirectOtpCompilerNames;
using S = DirectOtpServiceNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private DirectOtpValue ProjectList(object[] expression)
    {
        if (iteration is not null || expression is not [T.Comprehension, var position, object[] body, var qualifiers]
            || P.Each(qualifiers).ToArray() is not [object[] generator, .. var filters]
            || generator is not [T.Generator or K.StrictGenerator, _, object[] pattern, object[] entries]
            || graph.Folded(name, arity))
            throw Unsupported(expression);
        var outer = variables;
        if (DirectOtpTraversalGraph.Variables(pattern).Any(outer.ContainsKey))
            throw Unsupported(pattern);
        int free = DirectOtpTraversalGraph.Variables(body)
            .Concat(filters.SelectMany(DirectOtpTraversalGraph.Variables))
            .Where(outer.ContainsKey).Distinct(StringComparer.Ordinal).Count();
        var input = Store(Value(entries));
        var result = Fresh();
        code.Line("var " + result + " = new List<Term>();");
        int line = SourceLine(position);
        string index = Number(sequence++);
        string generated = "-" + DirectOtpEmitter.Mfa(name, arity) + S.Comprehension + index + K.ProjectionMiddle + index + "-";
        string cell = Fresh();
        calls.Add(T.ErrorCall);
        code.Line("using (" + Frame(line) + ".Enter(context))");
        code.Begin();
        iteration = (emitter.Atom(generated), free + 1);
        code.Line("while (" + input.Code + " is not Nil)");
        code.Begin();
        code.Line("await context.ChargeAsync(1);");
        code.Line("using var " + Fresh() + " = " + result + ".Count == 0 ? null : " + Frame(line) + ".Enter(context);");
        code.Line("if (" + input.Code + " is not Cons " + cell + ")");
        code.Begin();
        code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), " + input.Code + "));");
        code.End();
        code.Line(input.Code + " = " + cell + ".Tail;");
        variables = new Dictionary<string, DirectOtpValue>(outer, StringComparer.Ordinal);
        var tests = new List<string>();
        var matcher = new DirectOtpPattern(
            emitter,
            variables,
            tests,
            Fresh,
            true,
            true,
            true
        );
        matcher.Pattern(pattern, cell + ".Head");
        if (tests.Count != 0)
        {
            code.Line("if (!(" + code.JoinConditions(tests, "&&") + "))");
            code.Begin();
            if (generator[0] is K.StrictGenerator)
                code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), " + cell + ".Head));");
            else
                code.Line("continue;");
            code.End();
        }
        foreach (var filter in filters)
        {
            var selected = Store(Value(filter));
            code.Line("if (" + selected.Code + " is Atom { Name: ErlangBooleanAtoms.False })");
            code.Line("    continue;");
            code.Line("if (" + selected.Code + " is not Atom { Name: ErlangBooleanAtoms.True })");
            code.Begin();
            code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadFilter), " + selected.Code + "));");
            code.End();
        }
        code.Line(result + ".Add(" + code.Render(Value(body)) + ");");
        variables = outer;
        iteration = null;
        code.End();
        code.End();

        return new("Cons.From(" + result + ")");
    }
}
