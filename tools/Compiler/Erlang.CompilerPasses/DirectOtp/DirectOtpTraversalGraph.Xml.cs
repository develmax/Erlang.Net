using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using X = DirectOtpXmlNames;

internal sealed partial class DirectOtpTraversalGraph
{
    // OTP tests non-cons input for exact equality with [] to produce
    // the result of the two terminal branches of whitespace/1.
    private static bool XmlWhitespace(object[] function)
    {
        if (function is not [N.Function, _, X.Whitespace, 1L, var clauses]
            || P.Each(clauses).ToArray() is not [object[] empty, object[] loop, object[] other]
            || P.Each(empty[2]).ToArray() is not [object[] start] || start is not [N.EmptyList, _]
            || P.Each(empty[3]).Any() || P.Each(empty[4]).ToArray() is not [object[] yes] || yes is not [N.Literal, _, C.True]
            || P.Each(other[2]).ToArray() is not [object[] wildcard] || wildcard is not [N.Variable, _, N.Ignored]
            || P.Each(other[3]).Any() || P.Each(other[4]).ToArray() is not [object[] no] || no is not [N.Literal, _, C.False]
            || P.Each(loop[2]).ToArray() is not [object[] list] || list is not [N.List, _, object[] head, object[] tail]
            || head is not [N.Variable, _, string first] || tail is not [N.Variable, _, string rest]
            || P.Each(loop[4]).ToArray() is not [object[] call] || call is not [N.Call, _, object[] target, var args]
            || target is not [N.Literal, _, X.Whitespace] || P.Each(args).ToArray() is not [object[] next]
            || next is not [N.Variable, _, string remaining] || remaining != rest)
            return false;
        var tests = P.Each(loop[3]).ToArray();
        if (tests.Length != X.Spaces.Length)
            return false;
        for (int i = 0; i < tests.Length; i++)
        {
            if (P.Each(tests[i]).ToArray() is not [object[] guard] || guard is not [T.Operator, _, T.Equal, object[] value, object[] limit]
                || value is not [N.Variable, _, string name] || name != first
                || limit is not [N.Integer, _, long code] || code != X.Spaces[i])
                return false;
        }

        return true;
    }
}
