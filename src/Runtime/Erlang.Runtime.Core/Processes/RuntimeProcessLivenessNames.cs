namespace Erlang;

internal static class RuntimeProcessLivenessNames
{
    internal const string InternalModule = "erts_internal";
    internal const string DynamicNodeName = "dynamic_node_name";
    internal static readonly TupleTerm DynamicNodeNameKey = Term.Tuple(Term.A(InternalModule), Term.A(DynamicNodeName));
}
