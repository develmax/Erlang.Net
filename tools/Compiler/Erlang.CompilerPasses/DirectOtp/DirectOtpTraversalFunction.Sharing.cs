using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using H = DirectOtpSharingNames;
using T = DirectOtpTraversalNames;
using S = DirectOtpServiceNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private object[]? returnedCall;

    private DirectOtpValue ReturnValue(
        object value,
        string binding,
        string? result,
        object[] remaining
    )
    {
        if (graph.Module != H.Module || result is not null || value is not object[] source
            || remaining[^1] is not object[] last || last is not [N.Variable, _, string variable] || variable != binding)
            return Value(value);

        // Release mode erases the assertions between a call and the same
        // result. Preserve the actual tuple match, but omit the eliminated
        // continuation only on the direct call, never on its arguments.
        if (source is [N.Call, _, _, _] && remaining[..^1].All(item => item is object[] skip
            && skip is [N.Literal, _, H.Skip]))
            return ReturnedValue(value, source);
        if (remaining is not [object[] check, _] || check is not [N.Variable, _, string field]
            || source is not [N.Match, _, object[] pair, object[] call] || call is not [N.Call, _, _, _]
            || pair is not [N.Tuple, _, var items] || P.Each(items).ToArray() is not [object[] first, object[] second]
            || first is not [N.Variable, _, string capture] || capture != field || variables.ContainsKey(field)
            || second is not [N.Variable, _, N.Ignored])
            return Value(value);

        return ReturnedValue(value, call);
    }

    private DirectOtpValue ReturnedValue(object value, object[] call)
    {
        var prior = returnedCall;
        returnedCall = call;
        var projected = Value(value);
        returnedCall = prior;

        return projected;
    }

    private static bool SetInput(object list)
        => list is object[] call && call is [N.Call, _, object[] target, var args]
            && target is [N.Remote, _, object[] module, object[] function]
            && module is [N.Literal, _, H.Sets] && function is [N.Literal, _, H.ToList]
            && P.Each(args).ToArray() is [object[] variable] && variable is [N.Variable, _, _];

    // Anonymous functions and list comprehensions share the lexical
    // counter. Only the comprehension occupies a label in its clause.
    private string CapturedSuffix(object[] expression)
    {
        int functions = 0;
        int index = -1;

        void Visit(object node)
        {
            if (node is object[] row)
            {
                if (row is [T.Lambda, _, object[] lambda] && lambda is [T.Alternatives, _])
                {
                    functions++;

                    return;
                }
                if (row is [T.Comprehension, _, _, _])
                {
                    if (index != -1 || !ReferenceEquals(row, expression))
                        throw Unsupported(expression);
                    index = functions;

                    return;
                }
                foreach (var member in row)
                    Visit(member);
            }
            else if (node is P.Link list)
                foreach (var item in P.Each(list))
                    Visit(item);
        }

        foreach (var clause in clauses)
            Visit(clause);
        if (index < 0)
            throw Unsupported(expression);

        return S.Comprehension + Number(index) + S.ComprehensionEnd;
    }
}
