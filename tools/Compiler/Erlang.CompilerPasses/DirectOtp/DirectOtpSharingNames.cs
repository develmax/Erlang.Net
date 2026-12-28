using P = Erlang.Compiler.Passes.PassPrimitives;
using S = DirectOtpServiceNames;

internal static class DirectOtpSharingNames
{
    internal const string Sets = "sets";
    internal const string ToList = "to_list";
    internal const string AddElement = "add_element";
    internal const string AccumulateEdges = "accumulate_edges/3";
    internal const string HasEdges = "has_out_edges/2";
    internal const string MeetElements = "meet_in_args_elems1/2";
    internal const string TupleElements = "merge_tuple_elems/4";
    internal const string Skip = "skip";
    internal const string Edge = "add_edge";
    internal const string Vertex = "add_vertex";
    internal const string Graph = "graph";
    internal const string Status = "get_status/2";
    internal const string EdgeStep = "add_edge/4";
    internal const string VertexStep = "add_vertex/3";
    internal const string Module = "beam_ssa_ss";

    internal static bool Inline(object[] declaration, DirectOtpPlan.Input input)
        => input.Module == Module && input.Folded is [AccumulateEdges, EdgeStep, VertexStep, HasEdges, MeetElements, TupleElements]
            && declaration is [S.Inline, var methods] && P.Each(methods).ToArray() is [object[] edge, object[] vertex]
            && edge is [Edge, 4L] && vertex is [Vertex, 3L]
            && input.Exports.Contains(Status, StringComparer.Ordinal)
            && !input.Exports.Any(name => name is EdgeStep or VertexStep);

    internal static bool Allowed(string key) => key is
        "graph:add_edge/4" or "graph:add_vertex/3" or "graph:del_vertex/2" or "graph:fold_vertices/3"
        or "graph:has_vertex/2" or "graph:in_edges/2" or "graph:in_neighbours/2" or "graph:new/0"
        or "graph:no_vertices/1" or "graph:out_edges/2" or "graph:out_neighbours/2" or "graph:vertex/2"
        or "graph:vertex/3" or "graph:vertices/1" or "graph:vertices_with_labels/1"
        or DirectOtpDataNames.AllItems or "maps:merge/2" or "ordsets:is_empty/1" or "sets:is_empty/1";
}
