using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using U = DirectOtpUtilityNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // The release optimizer folds trunc/1 away after integer range growth.
    // The generated code retains the declared primitive and checks its result.
    private void CheckRangeGrowth(object[] call, object[] inputs)
    {
        if (!Same(U.NewKey, 5) || inputs is not [object[] product]
            || product is not [T.Operator, _, DirectOtpServiceNames.Multiply, object[] range, object[] multiplier]
            || range is not [N.Variable, _, _] || Value(range).Code != "args[1]"
            || multiplier is not [N.Integer, _, 10L])
            throw Unsupported(call);
    }

    private bool NameServerPid(object[] pid)
        => graph.Module == U.NameServer && Remote(
            pid,
            N.Erlang,
            U.Get,
            out var args
        )
            && args is [object[] module] && module is [N.Literal, _, U.NameServer];

    // The receive clauses here are unguarded tuple patterns. Reuse the
    // regular matcher for both mailbox selection and the chosen branch.
    private void ReceiveMessage(object[] expression)
    {
        if (!Same(U.Requests, 1) && !Same(U.ServerLoop, 2))
            throw Unsupported(expression);
        object[] branches = P.Each(expression[2]).ToArray();
        if (branches.Length == 0)
            throw Unsupported(expression);
        string message = Fresh();
        string candidate = Fresh();
        code.Line("Term " + message + ";");
        code.Line("using (" + Frame(SourceLine(expression[1])) + ".Enter(context))");
        code.Begin();
        code.Line(message + " = (await context.ReceiveAsync<Term>(" + candidate + " =>");
        code.Begin();
        foreach (object branch in branches)
        {
            if (branch is not object[] row || row is not [N.Clause, _, var patterns, var guards, _]
                || P.Each(guards).Any() || P.Each(patterns).ToArray() is not [object[] tuple]
                || tuple is not [N.Tuple, _, _])
                throw Unsupported(branch);
            var bindings = new Dictionary<string, DirectOtpValue>(variables, StringComparer.Ordinal);
            var terms = new List<string>();
            var matcher = new DirectOtpPattern(
                emitter,
                bindings,
                terms,
                Fresh,
                true,
                true,
                true,
                code,
                true
            );
            matcher.Pattern(tuple, candidate);
            if (terms.Count == 0)
                throw Unsupported(tuple);
            code.Line("if (" + code.JoinConditions(terms, "&&") + ")");
            code.Line("    return " + candidate + ";");
        }
        code.Separate();
        code.Line("return null;");
        code.End("))!;");
        code.End();

        if (!Clauses(branches, [message], null))
            code.Line("throw " + Frame(SourceLine(expression[1])) + ".Case(context, " + message + ");");
    }
}
