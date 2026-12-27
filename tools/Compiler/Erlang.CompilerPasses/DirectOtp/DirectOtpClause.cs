using System.Globalization;
using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;

internal sealed class DirectOtpClause(
    DirectOtpEmitter emitter,
    SortedSet<string> sourceCalls,
    string function,
    int index,
    DirectOtpGraph? graph,
    SortedSet<string> imports,
    bool localBody
)
{
    private readonly Dictionary<string, DirectOtpValue> bindings = new(StringComparer.Ordinal);
    private readonly List<string> conditions = [];
    private int temporary;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private string Fresh() => "item" + Number(index) + "_" + Number(temporary++);

    internal static InvalidDataException Unsupported(object node)
        => DirectOtpInspection.Describe(new InvalidDataException(DirectOtpDiagnostics.Unsupported + P.Show(node)), node);

    internal static int SourceLine(object value) => value switch
    {
        long line => checked((int)line),
        object[] { Length: 2 } position when position[0] is long line => checked((int)line),
        P.Link positions when P.Each(positions).ToArray() is [object[] generated, object[] location]
            && generated is [DirectOtpControlNames.Generated, DirectOtpControlNames.True]
            && location is [DirectOtpControlNames.Location, var source] => SourceLine(source),
        _ => throw Unsupported(value)
    };

    internal bool Emit(DirectOtpCode code, object node, int arity)
    {
        if (node is not object[] { Length: 5 } fields || fields[0] is not N.Clause)
            throw Unsupported(node);
        object[] patterns = P.Each(fields[2]).ToArray();
        if (patterns.Length != arity)
            throw Unsupported(node);
        for (int argument = 0; argument < arity; argument++)
            Pattern(patterns[argument], "args[" + Number(argument) + "]");
        Guard(fields[3]);
        if (conditions.Count != 0)
        {
            code.Line("if (" + string.Join(" && ", conditions) + ")");
            code.Begin();
        }
        object[] body = P.Each(fields[4]).ToArray();
        if (body.Length == 0)
            throw Unsupported(node);
        bool hasLocal = false;
        foreach (object previous in body.SkipLast(1))
        {
            if (previous is object[] { Length: 3 } literal && literal[0] is N.Literal)
                continue;
            if (previous is not object[] { Length: 4 } match || match[0] is not N.Match
                || match[2] is not object[] { Length: 3 } target || target[0] is not N.Variable
                || target[2] is not string variable || variable == N.Ignored || bindings.ContainsKey(variable))
                throw Unsupported(previous);
            string local = Fresh();
            code.Line("Term " + local + " = " + code.Render(Value(match[3])) + ";");
            bindings.Add(variable, new(local));
            hasLocal = true;
        }

        if (body[^1] is object[] { Length: 4 } call && call[0] is N.Call && !localBody)
        {
            if (graph is null)
                ExplicitError(code, call, arity);
            else
                TailCall(code, call);
        }
        else if (body[^1] is object[] { Length: 4 } branch && branch[0] is N.Case && graph is not null)
        {
            Branch(code, branch, arity);
        }
        else
        {
            if (hasLocal || conditions.Count == 0 && index != 0)
                code.Line();
            string value = code.Render(Value(body[^1]));
            code.Line(localBody ? "return " + value + ";" : "return ValueTask.FromResult<Term>(" + value + ");");
        }

        if (conditions.Count != 0)
            code.End();

        return conditions.Count == 0;
    }

    private void Pattern(object node, string value)
        => new DirectOtpPattern(
            emitter,
            bindings,
            conditions,
            Fresh,
            graph is not null,
            false
        ).Pattern(node, value);

    private void Guard(object guards)
    {
        var alternatives = P.Each(guards).ToArray();
        if (alternatives.Length == 0)
            return;
        if (alternatives.Length != 1 || P.Each(alternatives[0]).ToArray() is not [object[] test])
            throw Unsupported(guards);
        if (test is not [N.Call, _, object[] callee, var arguments] || callee is not [N.Literal, _, string name]
            || P.Each(arguments).ToArray() is not [object[] argument]
            || argument is not [N.Variable, _, string variable] || !bindings.TryGetValue(variable, out var binding))
            throw Unsupported(guards);
        switch (name)
        {
            case N.AtomGuard:
                sourceCalls.Add(N.AtomGuardMfa);
                conditions.Add(binding.Code + " is Atom");
                break;
            case N.IntegerGuard:
                sourceCalls.Add(N.IntegerGuardMfa);
                conditions.Add(binding.Code + " is Integer");
                break;
            default:
                throw Unsupported(guards);
        }
    }

    private DirectOtpValue Value(object node)
    {
        if (node is not object[] fields)
            throw Unsupported(node);
        switch (fields)
        {
            case [N.Variable, _, string variable] when bindings.TryGetValue(variable, out var value):
                return value;
            case [N.Literal, _, string atom]:
                return new("Term.A(" + emitter.Atom(atom) + ")");
            case [N.Integer, _, long number]:
                return new("Term.I(" + Number(number) + ")");
            case [N.Tuple, _, var items]:
                var elements = P.Each(items).Select(Value).ToArray();
                if (elements.Length == 0)
                    throw Unsupported(node);

                return new("Term.Tuple", elements);
            case [N.Call, _, object[] target, var args] when graph is not null && target is [N.Literal, _, string name]:
                var values = P.Each(args).Select(Value).ToArray();
                sourceCalls.Add(graph.Local(name, values.Length));

                return new(DirectOtpEmitter.Body(name, values.Length), new DirectOtpValue("context"), new DirectOtpValue("[", values));
            case [N.Map, _, var fieldsValue] when graph is not null:
                var fieldsList = new List<DirectOtpValue>();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (object entry in P.Each(fieldsValue))
                {
                    if (entry is not object[] field || field is not [N.Field, _, object[] key, var fieldValue]
                        || key is not [N.Literal, _, string literal] || !keys.Add(literal))
                        throw Unsupported(entry);
                    fieldsList.Add(new DirectOtpValue("new", Value(key), Value(fieldValue)));
                }

                return new("new MapTerm", new DirectOtpValue("[", fieldsList.ToArray()));
            case [N.EmptyList, _]:
                return new("Nil.Value");
            case [N.List, _, _, _]:
                return new("Term.List", ListValues(node));
            default:
                throw Unsupported(node);
        }
    }

    private DirectOtpValue[] ListValues(object node)
    {
        var items = new List<DirectOtpValue>();
        while (node is object[] { Length: 4 } cell && cell[0] is N.List)
        {
            items.Add(Value(cell[2]));
            node = cell[3];
        }
        if (node is not object[] { Length: 2 } tail || tail[0] is not N.EmptyList)
            throw Unsupported(node);

        return items.ToArray();
    }

    private DirectOtpValue Remote(object[] call)
    {
        if (graph is null || call is not [N.Call, _, object[] target, var arguments]
            || target is not [N.Remote, _, object[] module, object[] callee]
            || module is not [N.Literal, _, N.Supervisor] || callee is not [N.Literal, _, string name])
            throw Unsupported(call);
        object[] args = P.Each(arguments).ToArray();
        string key = graph.Remote(name, args);
        sourceCalls.Add(key);
        imports.Add(key);

        return new DirectOtpValue(
            "context.Runtime.Modules.Call",
            new DirectOtpValue("context"),
            new DirectOtpValue(emitter.Atom(N.Supervisor)),
            new DirectOtpValue(emitter.Atom(name)),
            new DirectOtpValue("[", args.Select(Value).ToArray())
        );
    }

    private void TailCall(DirectOtpCode code, object[] call)
    {
        code.Line("using var tail = context.EnterSourceTailCall(Module, " + function + ");");
        code.Line();
        code.Line("return " + code.Render(Remote(call)) + ";");
    }

    private void Branch(DirectOtpCode code, object[] branch, int arity)
    {
        if (branch[2] is not object[] call)
            throw Unsupported(branch);
        var pending = Remote(call);
        code.Line("using var tail = context.EnterSourceTailCall(Module, " + function + ");");
        code.Arguments("var frame = new CollectionFrame(", ["Module", function, Number(arity), Number(SourceLine(call[1]))], ");");
        code.Line("Term result;");
        code.Line("using (frame.Enter(context))");
        code.Begin();
        code.Line("result = await " + code.Render(pending) + ";");
        code.End();
        bool exhaustive = false;
        foreach (object row in P.Each(branch[3]))
        {
            if (exhaustive || row is not object[] clause || clause is not [N.Clause, _, var patterns, var guards, var values]
                || P.Each(patterns).ToArray() is not [var match] || P.Each(guards).Any()
                || P.Each(values).ToArray() is not [var body])
                throw Unsupported(row);
            var original = bindings.ToArray();
            int start = conditions.Count;
            Pattern(match, "result");
            exhaustive = conditions.Count == start;
            if (!exhaustive)
            {
                code.Line("if (" + string.Join(" && ", conditions.Skip(start)) + ")");
                code.Begin();
            }
            else
            {
                code.Line();
            }
            code.Line("return " + code.Render(Value(body)) + ";");
            if (!exhaustive)
                code.End();
            conditions.RemoveRange(start, conditions.Count - start);
            bindings.Clear();
            foreach (var pair in original)
                bindings.Add(pair.Key, pair.Value);
        }
        if (!exhaustive)
            throw Unsupported(branch);
    }

    private void ExplicitError(DirectOtpCode code, object[] call, int arity)
    {
        // Only a literal badarg with the unmodified argument list can be
        // lowered to the source error helper. No guest call remains.
        if (call[2] is not object[] { Length: 4 } target
            || target is not [N.Remote, _, object[] module, object[] name]
            || module is not [N.Literal, _, N.Erlang] || name is not [N.Literal, _, N.Error]
            || P.Each(call[3]).ToArray() is not [object[] reason, var arguments]
            || reason is not [N.Literal, _, N.BadArgument])
            throw Unsupported(call);
        var values = ListValues(arguments);
        if (values.Length != arity || values.Where((v, i) => v.Code != "args[" + Number(i) + "]").Any())
            throw Unsupported(call);
        sourceCalls.Add(N.ErrorMfa);
        code.Arguments("throw DirectOtpFailure.BadArgument(", ["context", "Module", function, "args", Number(SourceLine(call[1]))], ");");
    }
}
