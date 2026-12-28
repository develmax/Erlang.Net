using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using X = DirectOtpXmlNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // Each protected expression is one non-tail call. Match the handler
    // against the class, reason and captured stack. The of clause runs
    // outside the protected region and retains its own return address.
    private void XmlValidationTry(object[] expression)
    {
        if (expression is not [C.Try, _, var body, var of, var failures, var after]
            || P.Each(after).Any() || P.Each(body).ToArray() is not [object[] call]
            || call is not [N.Call, _, object[] target, var args] || target is not [N.Literal, _, string helper]
            || (name, arity, helper, P.Each(args).Count()) is not ((X.CheckDocument, 2, X.CheckElement, 4)
                or (X.CheckElement, 4, X.CheckAttributes, 3) or (X.Parse, 5, X.ParseAny, 3)))
            throw Unsupported(expression);
        var handlers = P.Each(failures).ToArray();
        var success = P.Each(of).ToArray();
        if (handlers.Length != (name == X.Parse ? 1 : 2) || success.Length != (name == X.CheckDocument ? 0 : 1))
            throw Unsupported(expression);
        foreach (var handler in handlers)
        {
            if (handler is not object[] row || row is not [N.Clause, _, var patterns, var guards, _]
                || P.Each(guards).Any() || P.Each(patterns).ToArray() is not [object[] pattern]
                || pattern is not [N.Tuple, _, var fields]
                || P.Each(fields).ToArray() is not [object[] kind, _, object[] stack]
                || kind is not [N.Literal, _, N.Error or C.Throw or T.Exit] || stack is not [N.Variable, _, _])
                throw Unsupported(handler);
            graph.CatchesThrow |= kind[2] is C.Throw;
        }

        string result = Fresh();
        string error = Fresh();
        string tuple = Fresh();
        code.Line("Term " + result + ";");
        code.Line("try");
        code.Begin();
        Statements([call], result);
        code.End();
        code.Line("catch (ErlangException " + error + ")");
        code.Begin();
        code.Line("Term " + tuple + " = Term.Tuple(Term.A(" + error + ".ExceptionClass), "
            + error + ".Reason, " + error + ".StackTraceTerm);");
        if (!Clauses(handlers, [tuple], null))
            code.Line("throw;");
        code.End();
        if (success.Length == 0)
        {
            code.Line();
            code.Line("return " + result + ";");
        }
        else if (!Clauses(success, [result], null))
            throw Unsupported(expression);
    }
}
