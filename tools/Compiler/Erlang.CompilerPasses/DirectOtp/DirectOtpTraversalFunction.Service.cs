using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using S = DirectOtpServiceNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private readonly HashSet<object[]> recordUpdates = [];

    // erl_expand_records emits a checked tuple update in a block. Only the
    // setelement calls covered by the tag and size test may lose their import
    // during release compilation.
    private DirectOtpValue Block(object[] statements)
    {
        int inheritedUpdates = recordUpdates.Count;
        object[] body = statements;
        string? prepared = null;
        if (graph.Library && statements.Length > 2)
        {
            var locals = new HashSet<string>(StringComparer.Ordinal);
            foreach (object statement in statements[..^2])
            {
                if (statement is not object[] bind || bind is not [N.Match, _, object[] lhs, _]
                    || lhs is not [N.Variable, _, string name0] || name0 == N.Ignored || variables.ContainsKey(name0) || !locals.Add(name0))
                    throw Unsupported(statement);
            }
            statements = statements[^2..];
        }
        else if (graph.Server && statements is [object[] before, _, _]
            && before is [N.Match, _, object[] binding, object[] expression]
            && binding is [N.Variable, _, string local] && !variables.ContainsKey(local)
            && expression is [N.Call, _, object[] function, _] && function is [N.Remote, _, _, _])
        {
            prepared = local;
            statements = statements[1..];
        }
        if (statements is not [object[] assign, object[] branch]
            || assign is not [N.Match, _, object[] key, object[] value]
            || key is not [N.Variable, _, string name] || value is not [N.Variable, _, _]
            || branch is not [N.Case, _, object[] target, var clauses] || target is not [N.Variable, _, string subject] || subject != name
            || P.Each(clauses).ToArray() is not [object[] success, object[] failure]
            || P.Each(success[3]).Any() || P.Each(failure[3]).Any()
            || P.Each(success[2]).ToArray() is not [object[] tuple] || tuple is not [N.Tuple, _, var entries]
            || P.Each(entries).ToArray() is not [object[] tag, .. var members] || tag is not [N.Literal, _, _]
            || !members.All(field => field is object[] item && item is [N.Variable, _, N.Ignored])
            || P.Each(success[4]).ToArray() is not [object[] update]
            || P.Each(failure[2]).ToArray() is not [object[] other] || other is not [N.Variable, _, N.Ignored]
            || P.Each(failure[4]).ToArray() is not [object[] call] || call is not [N.Call, _, object[] remote, var arguments]
            || remote is not [N.Remote, _, object[] m, object[] f] || m is not [N.Literal, _, N.Erlang] || f is not [N.Literal, _, N.Error]
            || P.Each(arguments).ToArray() is not [object[] reason] || reason is not [N.Tuple, _, var pair]
            || P.Each(pair).ToArray() is not [object[] kind, object[] bad] || kind is not [N.Literal, _, S.BadRecord]
            || bad is not [N.Variable, _, string invalid] || invalid != name)
            throw Unsupported(statements);

        while (update is [N.Call, _, object[] action, var inputs]
            && action is [N.Remote, _, object[] owner, object[] operation]
            && owner is [N.Literal, _, N.Erlang] && operation is [N.Literal, _, S.SetElementName]
            && P.Each(inputs).ToArray() is [object[] field, object[] source, object[] replacement]
            && field is [N.Integer, _, long index] && index > 1 && index <= members.Length + 1
            && (replacement is [N.Variable, _, _] || graph.Library && replacement is [N.List or N.Tuple or N.Literal, ..] or [N.EmptyList, _]
                || graph.Module == DirectOtpCallTypeNames.Module && replacement is [N.Map, _, var pairs] && !P.Each(pairs).Any()))
        {
            if (replacement is [N.Variable, _, string slot] && slot == prepared)
                prepared = null;
            recordUpdates.Add(update);
            update = source;
        }
        if (prepared is not null || recordUpdates.Count == inheritedUpdates || update is not [N.Variable, _, string original] || original != name)
            throw Unsupported(statements);
        string result = Fresh();
        code.Line("Term " + result + ";");
        var outer = variables;
        variables = new Dictionary<string, DirectOtpValue>(outer, StringComparer.Ordinal);
        Statements(body, result);
        if (recordUpdates.Count != inheritedUpdates)
            throw Unsupported(statements);
        variables = outer;

        return new(result);
    }

    private DirectOtpValue Conditional(object[] entries, int position)
    {
        string result = Fresh();
        code.Line("Term " + result + ";");
        if (!Clauses(entries, [], result))
        {
            if (!graph.Compiler)
                throw Unsupported(entries);
            code.Line("else");
            code.Begin();
            code.Line("throw " + Frame(position) + ".Error(context, Term.A(ErlangErrorReasons.IfClause));");
            code.End();
        }

        return new(result);
    }

    private DirectOtpValue Arithmetic(
        object position,
        string operationName,
        object left,
        object right
    )
    {
        object[] owner = [N.Literal, position, N.Erlang];
        object[] function = [N.Literal, position, operationName];
        object[] target = [N.Remote, position, owner, function];
        object[] call = [N.Call, position, target, P.From([left, right])];

        return Invoke(call, false, false);
    }

    // An ordinary comprehension over a literal list of pairs has a fixed
    // iteration count. Evaluate the input values in order before projecting
    // them. The transform can only read the option list and those two terms.
    private DirectOtpValue Properties(object[] expression)
    {
        if (comprehension || iteration is not null || expression is not [T.Comprehension, _, object[] body, var generators]
            || body is not [N.Call, _, object[] callee, var args]
            || callee is not [N.Remote, _, object[] module, object[] function]
            || module is not [N.Literal, _, S.ProplistsModule] || function is not [N.Literal, _, S.GetValue]
            || P.Each(generators).ToArray() is not [object[] generator]
            || generator is not [T.Generator, _, object[] pattern, var items] || pattern is not [N.Tuple, _, var pair]
            || P.Each(pair).ToArray() is not [object[] first, object[] second]
            || first is not [N.Variable, _, string key] || second is not [N.Variable, _, string value]
            || key == value || key == N.Ignored || value == N.Ignored
            || variables.ContainsKey(key) || variables.ContainsKey(value)
            || P.Each(args).ToArray() is not [object[] keyArg, object[] listArg, object[] valueArg]
            || keyArg is not [N.Variable, _, string firstArg] || firstArg != key
            || valueArg is not [N.Variable, _, string secondArg] || secondArg != value
            || listArg is not [N.Variable, _, string options] || !variables.ContainsKey(options))
            throw Unsupported(expression);
        comprehension = true;
        var values = new List<(DirectOtpValue Key, DirectOtpValue Value)>();
        while (items is object[] row && row is [N.List, _, object[] tuple, var tail])
        {
            if (tuple is not [N.Tuple, _, var cells] || P.Each(cells).ToArray() is not [var k, var v])
                throw Unsupported(tuple);
            values.Add((Store(Value(k)), Store(Value(v))));
            items = tail;
        }
        if (items is not object[] end || end is not [N.EmptyList, _] || values.Count == 0)
            throw Unsupported(expression);

        var output = new List<DirectOtpValue>();
        string projected = Fresh();
        code.Line("Term " + projected + ";");
        int returnLine = SourceLine(generator[1]);
        code.Line("using (" + Frame(returnLine) + ".Enter(context))");
        code.Begin();
        string lambda = "-" + DirectOtpEmitter.Mfa(name, arity) + S.Comprehension + Number(sequence++) + S.ComprehensionEnd;
        iteration = (emitter.Atom(lambda), 2);
        foreach (var item in values)
        {
            if (output.Count == 1)
                code.Line("using var " + Fresh() + " = " + Frame(returnLine) + ".Enter(context);");
            code.Line("await context.ChargeAsync(1);");
            variables.Add(key, item.Key);
            variables.Add(value, item.Value);
            output.Add(Invoke(body, false, false));
            variables.Remove(key);
            variables.Remove(value);
        }

        iteration = null;
        code.Line(projected + " = " + code.Render(new DirectOtpValue("Term.List", output.ToArray())) + ";");
        code.End();

        return new(projected);
    }
}
