using N = DirectOtpNames;
using C = DirectOtpControlNames;
using T = DirectOtpTraversalNames;
using D = DirectOtpDataNames;
using P = Erlang.Compiler.Passes.PassPrimitives;

internal sealed partial class DirectOtpTraversalFunction
{
    // A tail comprehension transfers control to its synthetic helper.
    // A boolean case with the exact truth table below can also transfer
    // directly, because lists:all/2 returns a boolean on every normal exit.
    private bool DataTail(object[] expression)
    {
        if (expression is [T.Comprehension, _, object[] action, _]
            && action is [N.Call, _, object[] local, var arguments]
            && local is [N.Literal, _, _] && P.Each(arguments).Count() == 1)
        {
            CollectUnary(expression, true);

            return true;
        }
        if (expression is not [N.Case, _, object[] subject, var alternatives]
            || subject is not [N.Call, _, object[] target, var inputs]
            || target is not [N.Remote, _, object[] module, object[] method]
            || module is not [N.Literal, _, T.Lists] || method is not [N.Literal, _, D.All]
            || P.Each(inputs).Count() != 2
            || P.Each(alternatives).ToArray() is not [object[] yes, object[] no]
            || !BooleanBranch(yes, true) || !BooleanBranch(no, false))
            return false;
        Invoke(subject, true, false);

        return true;
    }

    private static bool BooleanBranch(object[] clause, bool positive)
    {
        if (clause is not [N.Clause, _, var head, var guards, var body] || P.Each(guards).Any()
            || P.Each(head).ToArray() is not [object[] pattern] || P.Each(body).ToArray() is not [object[] result])
            return false;

        return positive
            ? pattern is [N.Literal, _, C.True] && result is [N.Literal, _, C.True]
            : pattern is [N.Variable, _, N.Ignored] && result is [N.Literal, _, C.False];
    }
}
