using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using R = DirectOtpServerNames;
using T = DirectOtpTraversalNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private bool LocalEffect(object[] pattern, object[] body)
        => pattern is [N.Variable, _, string name]
            && body is [N.Call, _, object[] action, var arguments]
            && action is [N.Literal, _, string method] && Same(method, 1)
            && P.Each(arguments).ToArray() is [object[] argument]
            && argument is [N.Variable, _, string key] && key == name;

    // Entering a nested list can only repeat the first clause when its
    // entire guard is is_list/1 on the supplied argument. Require the
    // remainder of its body to be a literal with no observable effects.
    private DirectOtpValue RecursiveEffect(object[] expression, object[] entries)
    {
        if (entries is not [N.Variable, _, string input] || sequence != 0
            || clauses[0] is not object[] first || first is not [N.Clause, _, var heads, var guards, var statements]
            || P.Each(heads).ToArray() is not [object[] head] || head is not [N.Variable, _, string parameter] || parameter != input
            || P.Each(guards).ToArray() is not [P.Link tests] || P.Each(tests).ToArray() is not [object[] guard]
            || guard is not [N.Call, _, object[] function, var arguments]
            || function is not [N.Remote, _, object[] owner, object[] operation]
            || owner is not [N.Literal, _, N.Erlang] || operation is not [N.Literal, _, R.ListGuard]
            || P.Each(arguments).ToArray() is not [object[] argument] || argument is not [N.Variable, _, string value] || value != input
            || P.Each(statements).ToArray() is not [var iterate, object[] result] || !ReferenceEquals(iterate, expression)
            || result is not [N.Literal, _, _])
            throw Unsupported(expression);

        calls.Add(T.ErrorCall);
        calls.Add(graph.Local(name, arity));
        string helper = "-" + DirectOtpEmitter.Mfa(name, arity) + T.GeneratedSuffix;
        int location = SourceLine(expression[1]);
        string caller = code.Render(FrameValue(location), 1);
        iteration = (emitter.Atom(helper), 1);
        string loop = code.Render(FrameValue(location), 1);
        iteration = null;
        sequence++;
        code.Arguments(
            "await DirectOtpManager.Visit(",
            ["context", code.Render(Value(entries)), caller, loop, DirectOtpEmitter.Method(name, arity)],
            ");"
        );

        return new(string.Empty);
    }

    private int RowProjection(object[] pattern, object[] body, object[] entries)
    {
        if (entries is not ([N.Variable, _, _] or [N.Call, _, _, _]))
            throw Unsupported(entries);
        var bound = new HashSet<string>(StringComparer.Ordinal);
        object[] rest = pattern;
        while (rest is [N.List, _, object[] field, object[] next])
        {
            if (field is not [N.Variable, _, string variable] || variable == N.Ignored
                || variables.ContainsKey(variable) || !bound.Add(variable))
                throw Unsupported(field);
            rest = next;
        }
        if (rest is not [N.EmptyList, _])
            throw Unsupported(rest);

        bool Bound(object entry) => entry is object[] value && value is [N.Variable, _, string name] && bound.Contains(name);

        if (!Bound(body) && !(body is [N.Tuple, _, var tuple] && P.Each(tuple).All(Bound)))
            throw Unsupported(body);

        return 1;
    }
}
