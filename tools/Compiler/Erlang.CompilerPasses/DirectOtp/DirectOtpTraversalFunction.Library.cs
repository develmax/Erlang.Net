using System.Globalization;
using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using S = DirectOtpServiceNames;
using R = DirectOtpServerNames;
using M = DirectOtpManagerNames;
using L = DirectOtpLibraryNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private DirectOtpValue Unary(object position, string op, object term)
    {
        object[] owner = [N.Literal, position, N.Erlang];
        object[] function = [N.Literal, position, op];
        object[] target = [N.Remote, position, owner, function];

        return Invoke([N.Call, position, target, P.From([term])], false, false);
    }

    // A guard BIF failure leaves the branch unselected. For a nonnegative
    // shift an integer has no remaining high bits exactly at this boundary.
    private string ShiftGuard(object[] shift, object[] limit)
    {
        if (shift is not [T.Operator, _, M.Shift, object[] value, object[] width]
            || width is not [N.Integer, _, long bits] || bits < 0 || bits > int.MaxValue
            || limit is not [N.Integer, _, 0L])
            throw Unsupported(shift);
        bool absolute = value is [N.Call, _, _, _];
        if (absolute)
        {
            if (value is not [N.Call, _, object[] call, var args]
                || call is not [N.Remote, _, object[] mod, object[] method]
                || mod is not [N.Literal, _, N.Erlang] || method is not [N.Literal, _, L.Abs]
                || P.Each(args).ToArray() is not [object[] variable])
                throw Unsupported(value);
            value = variable;
            calls.Add(L.AbsoluteCall);
        }
        if (value is not [N.Variable, _, _])
            throw Unsupported(value);
        calls.Add(L.ShiftCall);
        calls.Add(S.ExactCall);
        string local = Fresh();
        string integer = local + ".Value";
        string source = absolute ? "System.Numerics.BigInteger.Abs(" + integer + ")" : integer;

        return Operand(value) + " is Integer " + local + " && (" + source + " >> " + Number(bits) + ").IsZero";
    }

    private string IntegerTest(object[] left, object[] right, bool exact)
    {
        var checks = new List<string>();
        var known = new Dictionary<string, string>(StringComparer.Ordinal);

        string Expression(object term)
        {
            if (term is not object[] row)
                throw Unsupported(term);
            switch (row)
            {
                case [N.Variable, _, string name]:
                    if (!known.TryGetValue(name, out var identifier))
                    {
                        identifier = Fresh();
                        known.Add(name, identifier);
                        checks.Add(Operand(row) + " is Integer " + identifier);
                    }

                    return identifier + ".Value";
                case [N.Integer, _, 0L or 1L]:
                case [N.Integer, _, long mask] when graph.Data && mask is >= 2 and <= byte.MaxValue:
                    return Number((long)row[2]);
                case [T.Operator, _, L.BitwiseNot, var value]:
                    calls.Add(L.NotCall);

                    return "(~" + Expression(value) + ")";
                case [T.Operator, _, M.Remainder, object[] value, object[] modulus] when graph.Compiler
                    && value is [N.Variable, _, _] && modulus is [N.Variable, _, _]:
                    calls.Add(M.RemainderCall);
                    string dividend = Expression(value);
                    string divisor = Expression(modulus);
                    checks.Add("!" + divisor + ".IsZero");

                    return "(" + dividend + " % " + divisor + ")";
                case [T.Operator, _, M.And or S.Add, var a, var b]:
                    bool add = row[2] is S.Add;
                    calls.Add(add ? L.AddCall : L.AndCall);

                    return "(" + Expression(a) + (add ? " + " : " & ") + Expression(b) + ")";
                default:
                    throw Unsupported(term);
            }
        }

        if (right is not ([N.Variable, _, _] or [N.Integer, _, 0L])
            && !(graph.Data && right is [N.Integer, _, long mask] && mask is >= 1 and <= byte.MaxValue))
            throw Unsupported(right);
        calls.Add(exact ? S.ExactCall : T.ExactComparison);
        checks.Add(Expression(left) + (exact ? " == " : " != ") + Expression(right));

        return "(" + code.JoinConditions(checks, "&&", 2) + ")";
    }

    private DirectOtpValue PutField(object[] expression)
    {
        if (expression is not [N.Map, var at, object[] source, var entries] || source is not [N.Variable, _, _]
            || P.Each(entries).ToArray() is not [object[] update]
            || update is not [N.Field, _, object[] key, var value]
            || key is not [N.Literal, _, _] && !(graph.Compiler && key is [N.Variable, _, _]))
            throw Unsupported(expression);

        return new DirectOtpValue(
            "DirectOtpLibrary.Put",
            new DirectOtpValue("context"),
            FrameValue(SourceLine(at)),
            Value(source),
            Value(key),
            Value(value)
        );
    }

    // Restrict the map comprehension to a projection of the original
    // bindings. No user code observes key order, collisions or side effects.
    private DirectOtpValue FilterMap(object[] expression)
    {
        if (expression is not [L.Comprehension, var at, object[] output, var filters]
            || output is not [N.Field, _, object[] key, object[] value]
            || key is not [N.Variable, _, string first] || value is not [N.Variable, _, string second]
            || first == second || first == N.Ignored || second == N.Ignored
            || variables.ContainsKey(first) || variables.ContainsKey(second)
            || P.Each(filters).ToArray() is not [object[] source, object[] test]
            || source is not [L.MapGenerator, _, object[] pattern, object[] input]
            || pattern is not [T.ExactField, _, object[] k, object[] v] || input is not [N.Variable, _, _]
            || k is not [N.Variable, _, string a] || a != first || v is not [N.Variable, _, string b] || b != second
            || test is not [T.Operator, _, T.ExactMismatch, object[] item, object[] excluded]
            || item is not [N.Variable, _, string field] || field != second || excluded is not [N.Literal, _, _])
            throw Unsupported(expression);
        calls.Add(T.ExactComparison);
        calls.Add(L.MapBuild);
        calls.Add(L.MapIterate);
        calls.Add(L.MapRefill);
        calls.Add(T.ErrorCall);

        return Store(new DirectOtpValue(
            "await DirectOtpLibrary.Filter",
            new DirectOtpValue("context"),
            FrameValue(SourceLine(at)),
            Value(input),
            Value(excluded)
        ));
    }

    private DirectOtpValue FilterList(object[] expression)
    {
        if (iteration is not null || expression is not [T.Comprehension, var at, object[] output, var filters]
            || output is not [N.Variable, _, string name] || name == N.Ignored || variables.ContainsKey(name)
            || P.Each(filters).ToArray() is not [object[] source, object[] test]
            || source is not [T.Generator, _, object[] pattern, object[] rows] || rows is not [N.Variable, _, _]
            || pattern is not [N.Variable, _, string variable] || variable != name
            || test is not [N.Call, _, object[] local, var args] || local is not [N.Literal, _, string method]
            || Same(method, 1) || P.Each(args).ToArray() is not [object[] item]
            || item is not [N.Variable, _, string value] || value != name)
            throw Unsupported(expression);
        calls.Add(graph.Local(method, 1));
        calls.Add(S.ExactCall);
        calls.Add(T.ErrorCall);
        int location = SourceLine(at);
        string id = Number(sequence++);
        string lambda = "-" + DirectOtpEmitter.Mfa(this.name, arity) + S.Comprehension + id + "/1-" + id + "-";
        string result = Fresh();
        code.Line("Term " + result + ";");
        code.Line("using (" + Frame(location) + ".Enter(context))");
        code.Begin();
        code.Arguments(
            result + " = await DirectOtpLibrary.Select(",
            ["context", "Module", emitter.Atom(lambda), Number(location), code.Render(Value(rows)), DirectOtpEmitter.Method(method, 1)],
            ");"
        );
        code.End();

        return new(result);
    }

    // Expand only a Cartesian product with two fresh inputs on
    // the first axis. The second axis is literal or excludes zero.
    private DirectOtpValue Product(object[] expression)
    {
        if (expression is not [T.Comprehension, _, object[] body, var filters]
            || body is not [T.Operator, _, S.Multiply or L.IntegerDivision, object[] x, object[] y]
            || x is not [N.Variable, _, string first] || y is not [N.Variable, _, string second]
            || first == second || first == N.Ignored || second == N.Ignored
            || variables.ContainsKey(first) || variables.ContainsKey(second)
            || P.Each(filters).ToArray() is not [object[] left, object[] right, .. var rest])
            throw Unsupported(expression);

        DirectOtpValue[] Pair(object[] input, string variable)
        {
            if (input is not [T.Generator, _, object[] pattern, object[] items]
                || pattern is not [N.Variable, _, string name] || name != variable
                || items is not [N.List, _, object[] a, object[] tail]
                || tail is not [N.List, _, object[] b, object[] end] || end is not [N.EmptyList, _]
                || a is not [N.Variable, _, _] || b is not [N.Variable, _, _])
                throw Unsupported(input);

            return [Value(a), Value(b)];
        }

        var outer = Pair(left, first);
        if (body[2] is L.IntegerDivision)
            return Quotients(
                body,
                outer,
                right,
                rest
            );
        if (rest.Length != 0)
            throw Unsupported(expression);
        var inner = Pair(right, second);
        var results = new List<DirectOtpValue>();
        foreach (var a in outer)
        {
            variables.Add(first, a);
            foreach (var b in inner)
            {
                variables.Add(second, b);
                results.Add(Value(body));
                variables.Remove(second);
            }
            variables.Remove(first);
        }

        return new DirectOtpValue("Term.List", results.ToArray());
    }

    private DirectOtpValue Quotients(
        object[] body,
        DirectOtpValue[] numerators,
        object[] denominator,
        object[] filters
    )
    {
        string x = (string)((object[])body[3])[2];
        string y = (string)((object[])body[4])[2];
        if (denominator is not [T.Generator, _, object[] pattern, object[] rows] || rows is not [N.Variable, _, _]
            || pattern is not [N.Variable, _, string right] || right != y
            || filters is not [object[] filter] || filter is not [T.Operator, _, T.ExactMismatch, object[] lhs, object[] rhs]
            || lhs is not [N.Variable, _, string variable] || variable != y || rhs is not [N.Integer, _, 0L])
            throw Unsupported(denominator);
        calls.Add(T.ExactComparison);
        calls.Add(T.ErrorCall);
        var source = Store(Value(rows));
        string result = Fresh();
        code.Line("var " + result + " = new List<Term>();");
        foreach (var a in numerators)
        {
            string current = Fresh();
            string cell = Fresh();
            code.Line("Term " + current + " = " + source.Code + ";");
            code.Line("while (" + current + " is Cons " + cell + ")");
            code.Begin();
            code.Line("await context.ChargeAsync(1);");
            code.Line(current + " = " + cell + ".Tail;");
            code.Line("if (" + cell + ".Head.Equals(Term.I(0)))");
            code.Line("    continue;");
            variables.Add(x, a);
            variables.Add(y, new DirectOtpValue(cell + ".Head"));
            code.Line(result + ".Add(" + code.Render(Value(body)) + ");");
            variables.Remove(x);
            variables.Remove(y);
            code.End();
            code.Line("if (" + current + " is not Nil)");
            code.Line("    throw " + code.Render(FrameValue(SourceLine(denominator[1])), 1) + ".Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadGenerator), " + current + "));");
        }

        return new("Cons.From(" + result + ")");
    }
}
