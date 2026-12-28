using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using S = DirectOtpServiceNames;
using R = DirectOtpServerNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private static bool ClassHandler(object node) =>
        node is object[] clause && clause is [N.Clause, _, var patterns, _, _]
        && P.Each(patterns).ToArray() is [object[] head] && head is [N.Tuple, _, var terms]
        && P.Each(terms).ToArray() is [object[] kind, object[] reason, object[] trace]
        && kind is [N.Literal, _, N.Error] && reason is [N.Variable, _, N.Ignored]
        && trace is [N.Variable, _, N.Ignored];

    // Only the try body is protected. The clauses catch guest errors in
    // source order. Numeric comparison filters use already bound variables
    // and integer literals. No callback or new binding runs in a CLR filter.
    private DirectOtpValue TryErrors(object[] expression)
    {
        if (expression is not [C.Try, var position, var body, var success, var errors, var after]
            || P.Each(after).Any() || !P.Each(errors).Any())
            throw Unsupported(expression);
        var parent = variables;
        string destination = Fresh();
        string result = Fresh();
        string failed = Fresh();
        code.Line("Term " + destination + " = Nil.Value;");
        code.Line("Term " + result + " = Nil.Value;");
        code.Line("bool " + failed + " = false;");
        code.Line("try");
        code.Begin();
        variables = new Dictionary<string, DirectOtpValue>(parent, StringComparer.Ordinal);
        Statements(P.Each(body).ToArray(), result);
        variables = parent;
        code.End();
        bool terminated = false;
        foreach (object item in P.Each(errors))
        {
            if (terminated || !ClassHandler(item) || item is not object[] fields)
                throw Unsupported(item);
            string error = Fresh();
            var conditions = new List<string> { error + ".ExceptionClass == ErlangExceptionClasses.Error" };
            var alternatives = P.Each(fields[3]).ToArray();
            terminated = alternatives.Length == 0;
            foreach (object group in alternatives)
            {
                foreach (object test in P.Each(group))
                {
                    if (test is not object[] guard
                        || guard is not [T.Operator, _, C.Greater or S.Less or C.AtMost or C.AtLeast, object[] left, object[] right]
                        || left is not [N.Variable, _, _] || right is not [N.Integer, _, _])
                        throw Unsupported(test);
                }
            }
            AddGuards(conditions, fields[3]);
            code.Line("catch (ErlangException " + error + ") when (" + code.JoinConditions(conditions, "&&") + ")");
            code.Begin();
            code.Line(failed + " = true;");
            variables = new Dictionary<string, DirectOtpValue>(parent, StringComparer.Ordinal);
            Statements(P.Each(fields[4]).ToArray(), destination);
            variables = parent;
            code.End();
        }
        code.Line("if (!" + failed + ")");
        code.Begin();
        var clauses = P.Each(success).ToArray();
        if (clauses.Length == 0)
            code.Line(destination + " = " + result + ";");
        else if (!Clauses(clauses, [result], destination))
        {
            code.Line("else");
            code.Begin();
            code.Line("throw " + Frame(SourceLine(position)) + ".Error(context, Term.Tuple(Term.A(" + emitter.Atom(R.TryClause) + "), " + result + "));");
            code.End();
        }
        code.End();

        return new(destination);
    }
}
