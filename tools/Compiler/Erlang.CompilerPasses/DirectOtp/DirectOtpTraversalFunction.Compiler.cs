using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using P = Erlang.Compiler.Passes.PassPrimitives;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // ERTS collapses repeated return addresses, including recursive calls
    // from one site. Distinct sites on the same source line stay distinct.
    private readonly List<(string Field, DirectOtpValue Frame)> continuations = [];

    private string RecursiveFrame(int at)
    {
        string field = "Continuation_" + DirectOtpEmitter.Method(name, arity) + "_" + Number(continuations.Count);
        continuations.Add((field, FrameValue(at)));

        return field;
    }

    private void WriteContinuations()
    {
        foreach (var (field, frame) in continuations)
        {
            code.Separate();
            code.Line("private static readonly CollectionFrame " + field + " = " + code.Render(frame) + ";");
        }
    }

    private DirectOtpValue ExternalComparison(string operation)
    {
        string key = N.Erlang + ":" + DirectOtpEmitter.Mfa(operation, 2);
        calls.Add(key);
        imports.Add(key);
        var identity = new DirectOtpValue(
            "new ExternalFunctionIdentity",
            new DirectOtpValue("Term.A(" + emitter.Atom(N.Erlang) + ")"),
            new DirectOtpValue("Term.A(" + emitter.Atom(operation) + ")"),
            new DirectOtpValue(Number(2))
        );

        return Store(new DirectOtpValue(
            "context.Runtime.Functions.External",
            new DirectOtpValue("context.Runtime"),
            identity
        ));
    }

    private DirectOtpValue ProjectLocal(object[] expression)
    {
        if (comprehension || expression is not [T.Comprehension, var position, object[] body, var generators]
            || P.Each(generators).ToArray() is not [object[] generator]
            || generator is not [T.Generator, _, object[] parameter, var list]
            || parameter is not [N.Variable, _, string variable] || variable == N.Ignored || variables.ContainsKey(variable)
            || body is not [N.Call, _, object[] target, var args] || target is not [N.Literal, _, string local]
            || P.Each(args).ToArray() is not [object[] first, object[] argument] || argument is not [N.Variable, _, string item]
            || variable != item || Same(local, 2) || graph.Folded(local, 2) || graph.InlineCallback(local, 2)
            || first is not [N.Variable, _, string capture] || !variables.ContainsKey(capture))
            throw Unsupported(expression);
        comprehension = true;
        calls.Add(graph.Local(local, 2));
        calls.Add(T.ErrorCall);
        int location = SourceLine(position);
        string synthetic = emitter.Atom("-" + DirectOtpEmitter.Mfa(name, arity) + T.GeneratedSuffix);
        var input = Value(list);
        string held = code.Render(Store(Value(first)));
        string transform = "(execution, elements) => " + DirectOtpEmitter.Method(local, 2)
            + "(execution, [" + held + ", elements[0]])";
        string result = Fresh();
        code.Line("Term " + result + ";");
        code.Line("using (" + Frame(location) + ".Enter(context))");
        code.Begin();
        code.Arguments(
            result + " = await DirectOtpTraversal.Collect(",
            ["context", "Module", synthetic, Number(location), code.Render(input), transform, Number(2)],
            ");"
        );
        code.End();

        return new(result);
    }
}
