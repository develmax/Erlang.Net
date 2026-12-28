using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using R = DirectOtpServerNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // A guard BIF used as a comprehension filter skips the current
    // element on a bad map. A regular call would raise {badmap, Term}.
    private bool MapMembershipFilter(object filter)
    {
        if (graph.Module != DirectOtpSsaNames.Module || filter is not object[] expression
            || expression is not [N.Call, _, object[] target, var arguments]
            || target is not [N.Remote, _, object[] owner, object[] operation]
            || owner is not [N.Literal, _, N.Erlang] || operation is not [N.Literal, _, R.MapKey])
            return false;
        if (P.Each(arguments).ToArray() is not [object[] key, object[] map]
            || key is not [N.Variable, _, _] || map is not [N.Variable, _, _])
            throw Unsupported(expression);
        calls.Add(R.PrimitiveIsKey);
        string local = Fresh();
        code.Line("if (" + Operand(map) + " is not MapTerm " + local + " || !" + local + ".TryGet(" + Operand(key) + ", out _))");
        code.Line("    continue;");

        return true;
    }

    // In rename_vars/3 the lifted function and the inner projection
    // share a parent function. The release numbers the parent first.
    private bool RenameProjection(string local, object list)
        => graph.Module == DirectOtpSsaNames.Module && name == DirectOtpSsaNames.RenameLambda
            && arity == 3 && local == DirectOtpSsaNames.Rename
            && list is object[] variable && variable is [N.Variable, _, string input] && variables.ContainsKey(input);

    // The outer generator owns the map iterator. Its nested generator
    // consumes the list returned by a local function on each map value.
    private void SuccessorPairs(
        object[] body,
        object[] generator,
        string key,
        string value,
        string selected
    )
    {
        if (generator is not [T.Generator, var site, object[] pattern, object[] call]
            || pattern is not [N.Variable, _, string variable] || variable == N.Ignored || variables.ContainsKey(variable)
            || call is not [N.Call, _, object[] local, var arguments] || local is not [N.Literal, _, string target]
            || Same(target, 1) || graph.Folded(target, 1) || graph.InlineCallback(target, 1)
            || P.Each(arguments).ToArray() is not [object[] argument]
            || argument is not [N.Variable, _, string source] || source != value
            || body is not [N.Tuple, _, var pair] || P.Each(pair).ToArray() is not [object[] item, object[] origin]
            || item is not [N.Variable, _, string entry] || entry != variable
            || origin is not [N.Variable, _, string label] || label != key)
            throw Unsupported(generator);
        var outer = iteration;
        var input = Store(Value(call));
        int line = SourceLine(site);
        string cell = Fresh();
        code.Line("using (" + Frame(line) + ".Enter(context))");
        code.Begin();
        iteration = (emitter.Atom(ProjectionIdentity()), 3);
        code.Line("while (" + input.Code + " is not Nil)");
        code.Begin();
        code.Line("await context.ChargeAsync(1);");
        code.Line("if (" + input.Code + " is not Cons " + cell + ")");
        code.Begin();
        code.Line("throw " + Frame(line) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), " + input.Code + "));");
        code.End();
        variables.Add(variable, new DirectOtpValue(cell + ".Head"));
        code.Line(selected + ".Add(" + code.Render(Value(body)) + ");");
        variables.Remove(variable);
        code.Line(input.Code + " = " + cell + ".Tail;");
        code.End();
        code.End();
        iteration = outer;
    }
}
