using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using B = DirectOtpCallTypeNames;

internal sealed partial class DirectOtpTraversalFunction
{
    // The inlined zip projection belongs to types/3 in the release.
    // Only these closed, unary list generators use the pinned labels.
    private bool CallTypeProjection(
        object[] body,
        object[] generator,
        int free,
        int filters
    )
    {
        if (free != 0 || filters != 0 || generator is not [_, _, object[] pattern, object[] input]
            || input is not [N.Variable, _, _])
            return false;
        if (name == B.TupleSizes)
            return generator[0] is DirectOtpCompilerNames.StrictGenerator
                && pattern is [N.Tuple, _, var pair] && P.Each(pair).ToArray() is [object[] nested, object[] record]
                && nested is [N.Tuple, _, var key] && P.Each(key).ToArray() is [object[] size, object[] tag]
                && record is [N.Variable, _, _] && tag is [N.Variable, _, _]
                && size is [N.Variable, _, string index] && index != N.Ignored
                && body is [N.Variable, _, string result] && result == index;
        if (generator[0] is not T.Generator || pattern is not [N.Variable, _, string variable])
            return false;
        if (variable == N.Ignored)
            return name == B.Types && body is [N.Literal, _, B.Any]
                || name == B.Mixed && sequence == 1 && NumberType(body);
        if (body is not [N.Call, _, object[] target, var args] || target is not [N.Literal, _, string local]
            || P.Each(args).ToArray() is not [object[] first, .. var constants]
            || first is not [N.Variable, _, string element] || variable != element)
            return false;
        if (name == B.Lookup)
            return constants.Length == 0 && local == (sequence == 0 ? B.ProperCons : B.ProperList);
        if (local != B.Meet || constants is not [object[] type])
            return false;
        if (name == B.Mixed)
            return sequence == 0 && NumberType(type);

        return name is B.Zip or B.ZipWith && type is [N.Tuple, _, var fields]
            && P.Each(fields).ToArray() is [object[] list, object[] any, object[] empty]
            && list is [N.Literal, _, B.ListType] && any is [N.Literal, _, B.Any] && empty is [N.Literal, _, B.Terminator];
    }

    private static bool NumberType(object[] type)
        => type is [N.Tuple, _, var fields] && P.Each(fields).ToArray() is [object[] tag, object[] value]
            && tag is [N.Literal, _, B.NumberType] && value is [N.Literal, _, B.Any];
}
