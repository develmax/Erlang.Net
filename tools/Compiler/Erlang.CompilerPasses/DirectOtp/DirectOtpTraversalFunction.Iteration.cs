using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using S = DirectOtpServiceNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private int sequence;
    private (string Operation, int Arity)? iteration;

    private static bool PersistentCalls(object node, string name, int arity)
        => node is object[] row && row is [N.Call, _, object[] target, var arguments]
            && target is [N.Remote, _, object[] module, object[] function]
            && module is [N.Literal, _, S.Persistent] && function is [N.Literal, _, string action] && name == action
            && P.Each(arguments).Count() == arity;

    // The logger uses list comprehensions to visit a snapshot of persistent
    // values or a caller's module list. Bind each matching row before its
    // filters. Preserve the effects of earlier rows on an improper tail.
    private DirectOtpValue Iterate(object[] expression, bool discard)
    {
        if (iteration is not null || expression is not [T.Comprehension, var position, object[] body, var source]
            || P.Each(source).ToArray() is not [object[] generator, .. var filters]
            || generator is not [T.Generator, _, object[] pattern, object[] entries]
            || discard && !PersistentCalls(body, S.Put, 2) && !(graph.Manager && LocalEffect(pattern, body))
            || !discard && !graph.Server && body is not [N.Tuple, _, _])
            throw Unsupported(expression);
        if (graph.Manager && discard && LocalEffect(pattern, body))
        {
            if (filters.Length != 0)
                throw Unsupported(expression);

            return RecursiveEffect(expression, entries);
        }
        bool supplied = entries is [N.Variable, _, _];
        int? projectionArity = null;
        if (graph.Manager && !discard && pattern is [N.List, _, _, _] && filters.Length == 0)
            projectionArity = RowProjection(pattern, body, entries);
        else if (graph.Server && supplied && !discard)
            projectionArity = ProjectionArity(pattern, body, filters);
        else if (supplied
            ? !discard || pattern is not [N.Variable, _, string name] || name == N.Ignored || variables.ContainsKey(name) || filters.Length != 0
            : !PersistentCalls(entries, S.Get, 0) || pattern is not [N.Tuple, _, _])
            throw Unsupported(expression);

        calls.Add(T.ErrorCall);
        int index = sequence++;
        int location = SourceLine(position);
        var list = Store(Value(entries));
        string? result = discard ? null : Fresh();
        if (result is not null)
            code.Line("var " + result + " = new List<Term>();");
        string cell = Fresh();
        int returnLine = supplied ? location : SourceLine(generator[1]);
        code.Line("using (" + Frame(returnLine) + ".Enter(context))");
        code.Begin();
        code.Line("while (" + list.Code + " is not Nil)");
        code.Begin();
        code.Line("await context.ChargeAsync(1);");
        code.Line("if (" + list.Code + " is not Cons " + cell + ")");
        code.Begin();
        string lambda = "-" + DirectOtpEmitter.Mfa(this.name, arity) + S.Comprehension + Number(index) + S.ComprehensionEnd;
        string failure = Fresh();
        int sourceArity = projectionArity ?? (discard ? 2 : 1);
        iteration = (emitter.Atom(lambda), sourceArity);
        code.Arguments(
            "var " + failure + " = new CollectionFrame(",
            ["Module", iteration.Value.Operation, Number(sourceArity), Number(location)],
            ");"
        );
        // A list constructor retained by a previous successful projection
        // also remains suspended when the next generator tail is invalid.
        if (projectionArity is not null)
            code.Line("using var " + Fresh() + " = " + result + ".Count == 0 ? null : " + failure + ".Enter(context);");
        code.Line("throw " + failure + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), " + list.Code + "));");
        code.End();
        code.Line(list.Code + " = " + cell + ".Tail;");

        var outer = variables;
        variables = new Dictionary<string, DirectOtpValue>(outer, StringComparer.Ordinal);
        var tests = new List<string>();
        var matcher = new DirectOtpPattern(
            emitter,
            variables,
            tests,
            Fresh,
            true,
            true
        );
        matcher.Pattern(pattern, cell + ".Head");
        tests.AddRange(filters.Select(Guard));
        if (tests.Count != 0)
        {
            code.Line("if (!(" + code.JoinConditions(tests, "&&") + "))");
            code.Begin();
            code.Line("continue;");
            code.End();
        }
        if (discard)
            Invoke(body, false, true);
        else
        {
            // A kept item suspends its list constructor while the rest of
            // the comprehension runs. Consecutive instances share one
            // continuation in the source traceback.
            code.Line("using var " + Fresh() + " = " + result + ".Count == 0 ? null : " + Frame(returnLine) + ".Enter(context);");
            code.Line(result + ".Add(" + code.Render(Value(body)) + ");");
        }
        variables = outer;
        iteration = null;
        code.End();
        code.End();

        return new(result is null ? string.Empty : "Cons.From(" + result + ")");
    }
}
