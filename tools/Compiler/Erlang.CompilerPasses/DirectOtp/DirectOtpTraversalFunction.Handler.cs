using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using R = DirectOtpServerNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // Catch only guest exceptions. Evaluate the of clause and handler outside
    // the protected body so neither can catch its own errors.
    private DirectOtpValue TryHandler(object[] expression)
    {
        if (expression is not [C.Try, var position, var body, var success, var errors, var after]
            || P.Each(after).Any() || P.Each(errors).ToArray() is not [object[] clause]
            || clause is not [N.Clause, _, var patterns, var tests, var handler] || P.Each(tests).Any()
            || P.Each(patterns).ToArray() is not [object[] head] || head is not [N.Tuple, _, var terms]
            || P.Each(terms).ToArray() is not [object[] kind, object[] reason, object[] trace]
            || trace is not [N.Variable, _, N.Ignored])
            throw Unsupported(expression);
        string filter;
        if (kind is [N.Variable, _, N.Ignored] && reason is [N.Variable, _, N.Ignored])
            filter = "catch (ErlangException)";
        else if (kind is [N.Literal, _, C.Throw or N.Error] && reason is [N.Literal, _, string label])
        {
            graph.CatchesThrow |= kind[2] is C.Throw;
            string error = Fresh();
            string category = kind[2] is C.Throw ? "ErlangExceptionClasses.Throw" : "ErlangExceptionClasses.Error";
            filter = "catch (ErlangException " + error + ") when (" + error + ".ExceptionClass == " + category
                + " && " + error + ".Reason is Atom { Name: " + emitter.Atom(label) + " })";
        }
        else
            throw Unsupported(head);
        var parent = variables;
        string destination = Fresh();
        string result = Fresh();
        string failed = Fresh();
        code.Line("Term " + destination + ";");
        code.Line("Term " + result + ";");
        code.Line("bool " + failed + " = false;");
        code.Line("try");
        code.Begin();
        variables = new Dictionary<string, DirectOtpValue>(parent, StringComparer.Ordinal);
        Statements(P.Each(body).ToArray(), result);
        variables = parent;
        code.End();
        code.Line(filter);
        code.Begin();
        code.Line(result + " = Nil.Value;");
        code.Line(failed + " = true;");
        code.End();
        code.Line("if (" + failed + ")");
        code.Begin();
        variables = new Dictionary<string, DirectOtpValue>(parent, StringComparer.Ordinal);
        Statements(P.Each(handler).ToArray(), destination);
        variables = parent;
        code.End();
        code.Line("else");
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
