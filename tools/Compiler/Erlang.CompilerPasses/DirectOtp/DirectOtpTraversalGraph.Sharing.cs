using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using H = DirectOtpSharingNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalGraph
{
    // The explicit inline declaration substitutes the graph call into
    // its caller. Non-tail continuations keep the helper's source line.
    internal int? FoldedRemoteLine(string name, int arity)
    {
        if (Module != H.Module || name is not (H.Edge or H.Vertex))
            return null;
        string key = DirectOtpEmitter.Mfa(name, arity);
        if (!Folded(name, arity) || P.Each(functions[key][4]).ToArray() is not [object[] clause]
            || P.Each(clause[3]).Any() || P.Each(clause[4]).ToArray() is not [object[] assertion, object[] call]
            || assertion is not [N.Literal, _, H.Skip] || call is not [N.Call, var position, object[] target, var args]
            || target is not [N.Remote, _, object[] owner, object[] function] || owner is not [N.Literal, _, H.Graph]
            || function is not [N.Literal, _, string method] || method != name)
            throw Unsupported(key);
        object[] parameters = P.Each(clause[2]).ToArray();
        object[] values = P.Each(args).ToArray();
        if (parameters.Length != arity || values.Length != arity)
            throw Unsupported(key);
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i] is not object[] p || p is not [N.Variable, _, string parameter]
                || values[i] is not object[] v || v is not [N.Variable, _, string variable] || variable != parameter)
                throw Unsupported(key);
        }

        return SourceLine(position);
    }
}
