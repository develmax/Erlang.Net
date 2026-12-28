using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using S = DirectOtpServiceNames;
using R = DirectOtpServerNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private object[]? send;

    // A projection over supervisor rows can capture one external term.
    // The capture contributes to the source arity of its synthetic frame.
    private int ProjectionArity(object[] pattern, object[] body, object[] filters)
    {
        if (pattern is not [N.Tuple, _, var fields])
            throw Unsupported(pattern);
        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in P.Each(fields))
        {
            if (field is object[] literal && literal is [N.Literal, _, _])
                continue;
            if (field is not object[] item || item is not [N.Variable, _, string key]
                || variables.ContainsKey(key) || key == N.Ignored || !bound.Add(key))
                throw Unsupported(field);
        }

        bool Bound(object value) => value is object[] item && item is [N.Variable, _, string name] && bound.Contains(name);

        bool Captured(object value) => value is object[] item && item is [N.Variable, _, string name] && variables.ContainsKey(name);
        if (body is [N.Call, _, object[] local, var args] && local is [N.Literal, _, _]
            && P.Each(args).ToArray() is [var first, var second] && Captured(first) && Bound(second)
            && filters.Length == 0)
            return 2;
        if (filters is not [object[] test] || test is not [T.Operator, _, _, var left, var right] || !Bound(left))
            throw Unsupported(filters);
        if (Bound(body) && test[2] is S.Exact && Captured(right))
            return 2;
        if (body is [N.Tuple, _, var pair] && P.Each(pair).ToArray() is [object[] tag, var value]
            && tag is [N.Literal, _, _] && Bound(value) && test[2] is T.ExactMismatch
            && right is object[] excluded && excluded is [N.Literal, _, _])
            return 1;

        throw Unsupported(body);
    }

    private DirectOtpValue Map(object fields)
    {
        var values = new List<DirectOtpValue>();
        var keys = new HashSet<object>();
        foreach (object entry in P.Each(fields))
        {
            if (entry is not object[] field || field is not [N.Field, _, object[] key, var value]
                || !(key is [N.Literal, _, string] || graph.Compiler && key is [N.Integer, _, long]) || !keys.Add(key[2]))
                throw Unsupported(entry);
            values.Add(new DirectOtpValue("new", Value(key), Value(value)));
        }

        return new("new MapTerm", new DirectOtpValue("[", values.ToArray()));
    }

    private string RemoteNode(object[] left, object[] right)
    {
        static bool Node(object[] call) => call is [N.Call, _, object[] target, _]
            && target is [N.Remote, _, object[] module, object[] function]
            && module is [N.Literal, _, N.Erlang] && function is [N.Literal, _, R.Node];
        if (!Node(left) || !Node(right) || P.Each(right[3]).Any()
            || P.Each(left[3]).ToArray() is not [object[] value] || value is not [N.Variable, _, _])
            throw Unsupported(left);
        calls.Add(T.ExactComparison);
        calls.Add(R.TermNode);
        calls.Add(R.SelfNode);
        imports.Add(R.TermNode);
        imports.Add(R.SelfNode);

        return "await DirectOtpServer.RemoteNode(context, " + Operand(value) + ")";
    }

    private void BadArgument(object[] call)
    {
        if (P.Each(call[3]).ToArray() is not [object[] reason, var list]
            || reason is not [N.Literal, _, N.BadArgument] || graph.RelativeLocation)
            throw Unsupported(call);
        for (int i = 0; i < arity; i++)
        {
            if (list is not object[] cell || cell is not [N.List, _, object[] item, var tail]
                || item is not [N.Variable, _, _] || Value(item).Code != "args[" + Number(i) + "]")
                throw Unsupported(list);
            list = tail;
        }
        if (list is not object[] last || last is not [N.EmptyList, _])
            throw Unsupported(call);
        calls.Add(N.ErrorMfa);
        code.Arguments("throw DirectOtpFailure.BadArgument(", ["context", "Module", operation, "args", Number(SourceLine(call[1]))], ");");
    }

    private void Send(object[] expression)
    {
        if (send is not null || expression is not [T.Operator, var position, R.Send, object[] pid, object[] message]
            || pid is not [N.Variable, _, _] && !NameServerPid(pid) || message is not [N.Tuple, _, _])
            throw Unsupported(expression);
        object[] module = [N.Literal, position, N.Erlang];
        object[] action = [N.Literal, position, R.SendOperation];
        object[] target = [N.Remote, position, module, action];
        send = [N.Call, position, target, P.From([pid, message])];
        Invoke(send, false, true);
        send = null;
    }

    // Only catch errors raised during the protected call itself. An unmatched
    // of-clause raises try_clause outside the catch and keeps the result.
    private DirectOtpValue TryResult(object[] expression)
    {
        if (expression is not [C.Try, var position, var body, var success, var errors, var after]
            || !P.Each(success).Any() || P.Each(after).Any()
            || P.Each(body).ToArray() is not [object[] call] || call is not [N.Call, _, object[] target, _]
            || target is not [N.Remote, _, object[] module, _] || module is not [N.Literal, _, C.Ets]
            || P.Each(errors).ToArray() is not [object[] clause]
            || clause is not [N.Clause, _, var patterns, var tests, var result] || P.Each(tests).Any()
            || P.Each(patterns).ToArray() is not [object[] head] || head is not [N.Tuple, _, var terms]
            || P.Each(terms).ToArray() is not [object[] kind, object[] reason, object[] trace]
            || kind is not [N.Variable, _, N.Ignored] || reason is not [N.Variable, _, N.Ignored]
            || trace is not [N.Variable, _, N.Ignored] || P.Each(result).ToArray() is not [object[] fallback]
            || fallback is not ([N.Variable or N.Literal, _, _] or [N.EmptyList, _]))
            throw Unsupported(expression);
        string value = Fresh();
        string destination = Fresh();
        code.Line("Term " + destination + ";");
        string failed = Fresh();
        code.Line("Term " + value + ";");
        code.Line("bool " + failed + " = false;");
        code.Line("try");
        code.Begin();
        code.Line(value + " = " + code.Render(Value(call)) + ";");
        code.End();
        code.Line("catch (ErlangException)");
        code.Begin();
        code.Line(value + " = Nil.Value;");
        code.Line(failed + " = true;");
        code.End();
        code.Line("if (" + failed + ")");
        code.Begin();
        code.Line(destination + " = " + code.Render(Value(fallback)) + ";");
        code.End();
        code.Line("else");
        code.Begin();
        if (!Clauses(P.Each(success).ToArray(), [value], destination))
        {
            code.Line("else");
            code.Begin();
            code.Line("throw " + Frame(SourceLine(position)) + ".Error(context, Term.Tuple(Term.A(" + emitter.Atom(R.TryClause) + "), " + value + "));");
            code.End();
        }
        code.End();

        return new(destination);
    }
}
