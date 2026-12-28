using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using S = DirectOtpServiceNames;
using M = DirectOtpManagerNames;

internal sealed partial class DirectOtpTraversalGraph
{
    // Recognize a fraction returned by a local function, alone or as
    // the first member of the returned pair. The OTP compiler converts
    // the guarded integer multiplier to a float before the arithmetic.
    internal bool IntegerScale(string caller, int arity, object[] arguments)
    {
        if (arguments is not [object[] value, object[] size] || size is not [N.Variable, _, string count]
            || P.Each(functions[DirectOtpEmitter.Mfa(caller, arity)][4]).ToArray() is not [object[] branch]
            || P.Each(branch[3]).ToArray() is not [P.Link tests] || tests.Head is not object[] guard
            || !Unary(guard, N.IntegerGuard, count))
            return false;

        if (value is [N.Call, _, _, _])
            return Fraction(value, false);
        if (value is not [N.Variable, _, string variable]
            || P.Each(branch[4]).ToArray() is not [object[] assign, _]
            || assign is not [N.Match, _, object[] tuple, object[] call]
            || tuple is not [N.Tuple, _, var fields] || P.Each(fields).ToArray() is not [object[] head, _]
            || head is not [N.Variable, _, string first] || first != variable)
            return false;

        return Fraction(call, true);
    }

    private bool Fraction(object[] call, bool pair)
    {
        if (call is not [N.Call, _, object[] local, var arguments] || local is not [N.Literal, _, string name]
            || !functions.TryGetValue(DirectOtpEmitter.Mfa(name, P.Each(arguments).Count()), out var method)
            || P.Each(method[4]).ToArray() is not [object[] clause]
            || P.Each(clause[4]).ToArray() is not [.., object[] binding, object[] result]
            || binding is not [N.Match, _, object[] target, object[] calculation]
            || target is not [N.Variable, _, string variable] || !Floating(calculation))
            return false;
        if (pair)
        {
            if (result is not [N.Tuple, _, var fields] || P.Each(fields).ToArray() is not [object[] first, _])
                return false;
            result = first;
        }

        return result is [T.Operator, _, S.Subtract, object[] number, object[] truncated]
            && number is [N.Variable, _, string key] && key == variable
            && Unary(truncated, M.Truncate, variable);
    }

    private static bool Floating(object[] value) => value switch
    {
        [T.Operator, _, M.Divide, _, _] => true,
        [T.Operator, _, S.Add or S.Subtract, object[] left, object[] right] => Floating(left) || Floating(right),
        _ => false
    };

    private static bool Unary(object[] expression, string name, string variable)
        => expression is [N.Call, _, object[] target, var arguments]
            && target is [N.Remote, _, object[] module, object[] action]
            && module is [N.Literal, _, N.Erlang] && action is [N.Literal, _, string method] && name == method
            && P.Each(arguments).ToArray() is [object[] value] && value is [N.Variable, _, string key] && key == variable;
}
