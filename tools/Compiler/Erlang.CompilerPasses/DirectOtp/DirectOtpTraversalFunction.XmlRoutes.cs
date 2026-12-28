using N = DirectOtpNames;
using P = Erlang.Compiler.Passes.PassPrimitives;
using S = DirectOtpServiceNames;
using T = DirectOtpTraversalNames;
using X = DirectOtpXmlNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // Every entry into apply_cb/6 must carry the actual length of Args.
    // Text handlers receive a singleton and use their own tag as fallback.
    // A four-field element can retry once with the original tag prepended.
    private void CheckXmlRoute(object[] call, string target, object[] arguments)
    {
        if (target is not (X.Tag or X.DispatchTag or X.Dispatch))
            return;
        if (graph.Export(target, arguments.Length))
            throw Unsupported(call);
        foreach (object[] clause in clauses)
        {
            var inputs = P.Each(clause[2]).ToArray();
            var body = P.Each(clause[4]).ToArray();
            if (target == X.Tag && arguments is [_, _, _, object[] values, _])
            {
                if (Same(X.Tag, 5) && Matches(inputs, values, 3))
                    return;
                if ((Same(X.ExportDocument, 3) || name == X.ExportElement && arity is 2 or 3)
                    && body is [.., object[] bind, var last] && ReferenceEquals(call, last)
                    && bind is [N.Match, _, object[] variable, object[] list] && variable is [N.Variable, _, string id]
                    && Variable(values, id) && XmlElementArguments(list))
                    return;
            }
            if (target == X.DispatchTag && Same(X.Tag, 5) && arguments is [_, _, object[] payload]
                && Matches(inputs, payload, 3))
                return;
            if (target == X.Dispatch && body is [object[] statement]
                && (ReferenceEquals(call, statement) && XmlForward(inputs, arguments)
                    || XmlNextProvider(
                        statement,
                        call,
                        inputs,
                        arguments
                    )))
                return;
        }
        throw Unsupported(call);
    }

    private bool XmlForward(object[] inputs, object[] arguments)
    {
        if (name is X.DispatchText or X.DispatchCdata or X.DispatchComment && arity == 2)
            return arguments is [_, object[] method, object[] fallback, object[] list]
                && method is [N.Literal, _, string tag] && fallback is [N.Literal, _, string other] && tag == other
                && list is [N.List, _, _, object[] tail] && tail is [N.EmptyList, _];
        if (Same(X.DispatchTag, 3))
            return arguments is [_, _, object[] defaultTag, object[] passed]
                && defaultTag is [N.Literal, _, X.Element] && Matches(inputs, passed, 2);
        if (Same(X.Dispatch, 4))
            return arguments is [_, _, _, _, object[] measure] && XmlSameArguments(inputs, arguments)
                && Remote(
                    measure,
                    N.Erlang,
                    DirectOtpSsaNames.Length,
                    out var measured
                )
                && measured is [object[] list] && Matches(inputs, list, 3);
        if (Same(X.Dispatch, 5))
            return arguments is [_, _, _, _, _, object[] owner]
                && Matches(inputs, owner, 0) && XmlSameArguments(inputs, arguments);

        return Same(X.Dispatch, X.DispatchArity) && XmlRetry(inputs, arguments);
    }

    private static bool XmlSameArguments(object[] inputs, object[] arguments)
    {
        for (int i = 0; i < inputs.Length; i++)
        {
            if (arguments[i] is not object[] item || !Matches(inputs, item, i))
                return false;
        }

        return true;
    }

    private bool XmlNextProvider(
        object[] statement,
        object[] call,
        object[] inputs,
        object[] arguments
    )
        => Same(X.Dispatch, X.DispatchArity)
            && statement is [N.Case, _, _, var alternatives] && P.Each(alternatives).ToArray() is [_, object[] skip]
            && Branch(skip, DirectOtpControlNames.False, out var next) && ReferenceEquals(call, next)
            && inputs[0] is object[] providers && providers is [N.List, _, _, object[] rest]
            && rest is [N.Variable, _, string remaining] && remaining != N.Ignored
            && arguments is [object[] tail, object[] tag, object[] fallback, object[] payload, object[] count, object[] start]
            && Variable(tail, remaining) && Matches(inputs, tag, 1) && Matches(inputs, fallback, 2)
            && Matches(inputs, payload, 3) && Matches(inputs, count, 4) && Matches(inputs, start, 5);

    private static bool XmlDispatchEnd(object[] stop, object[] retry)
        => P.Each(stop[2]).ToArray() is [object[] exhausted, object[] tag, object[] fallback, _, _, _]
            && exhausted is [N.EmptyList, _] && tag is [N.Variable, _, string id] && id != N.Ignored && Variable(fallback, id)
            && !P.Each(stop[3]).Any() && P.Each(stop[4]).ToArray() is [object[] fail]
            && Remote(
                fail,
                N.Erlang,
                T.Exit,
                out _
            )
            && !P.Each(retry[3]).Any() && P.Each(retry[4]).ToArray() is [object[] repeat]
            && repeat is [N.Call, _, object[] target, var args] && target is [N.Literal, _, X.Dispatch]
            && XmlRetry(P.Each(retry[2]).ToArray(), P.Each(args).ToArray());

    private static bool XmlRetry(object[] inputs, object[] arguments)
        => inputs is [object[] empty, _, _, _, _, _] && empty is [N.EmptyList, _]
            && arguments is [object[] start, object[] tag, object[] fallback, object[] list, object[] count]
            && Matches(inputs, start, 5) && Matches(inputs, tag, 2) && Matches(inputs, fallback, 2)
            && list is [N.List, _, object[] previous, object[] tail] && Matches(inputs, previous, 1) && Matches(inputs, tail, 3)
            && count is [T.Operator, _, S.Add, object[] original, object[] one]
            && Matches(inputs, original, 4) && one is [N.Integer, _, 1L];

    private static bool Matches(object[] inputs, object[] expression, int position)
        => inputs[position] is object[] argument && argument is [N.Variable, _, string id]
            && id != N.Ignored && Variable(expression, id);

    private static bool XmlElementArguments(object[] value)
        => value is [N.List, _, _, object[] attributes]
            && attributes is [N.List, _, _, object[] state]
            && state is [N.List, _, _, object[] element]
            && element is [N.List, _, _, object[] rest]
            && rest is [N.EmptyList, _];
}
