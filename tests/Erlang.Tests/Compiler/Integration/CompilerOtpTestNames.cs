using M = Erlang.DirectOtpModuleNames;

namespace Erlang.Tests;

internal static class CompilerOtpTestNames
{
    internal const string Owners = "runtime/compiler-otp/isolated-owners-and-private-helpers";
    internal const string Width = "runtime/compiler-otp/tab-columns-and-zero-width-markup";
    internal const string Choice = "runtime/compiler-otp/choose-page-and-ribbon-boundary";
    internal const string Nesting = "runtime/compiler-otp/indentation-and-forced-line-break";
    internal const string LongText = "runtime/compiler-otp/long-text-tail-recursion";
    internal const string Errors = "runtime/compiler-otp/malformed-doc-and-no-layout";
    internal const string Persistence = "runtime/compiler-otp/graph-persistent-edges";
    internal const string Acyclic = "runtime/compiler-otp/graph-reject-back-edges";
    internal const string Connectivity = "runtime/compiler-otp/graph-connected-components";
    internal const string Bidirectional = "runtime/compiler-otp/graph-shortest-and-reverse-traversal";
    internal const string NumericKeys = "runtime/compiler-otp/graph-distinct-vertex-keys";
    internal const string GraphFold = "runtime/compiler-otp/graph-fold-over-hamt";
    internal const string Failure = "Generated compiler utility compatibility failed.";
    internal const int Count = 2;
    internal const int Required = 8;
    internal const int Exports = 83;
    internal const int Helpers = 80;
    internal const int Depth = 4096;
    internal const int TabWidth = 9;
    internal const string DocumentText = "text";
    internal const string NullText = "null_text";
    internal const string Format = "format";
    internal const string Nest = "nest";
    internal const string Sep = "sep";
    internal const string Above = "above";
    internal const string Beside = "beside";
    internal const string Break = "break";
    internal const string Hello = "hello";
    internal const string World = "world";
    internal const string Spaces = "hello world";
    internal const string Newlines = "hello\nworld";
    internal const string Indented = "hello\n  world\n";
    internal const string Tab = "a\tb";
    internal const string Markup = "<b>";
    internal const string Both = "<b>a\tb";
    internal const string Invalid = "bad";
    internal const string Absent = "empty";
    internal const string NoLayout = "no_layout";
    internal const string GraphNew = "new";
    internal const string GraphAcyclic = "acyclic";
    internal const string GraphAddVertex = "add_vertex";
    internal const string GraphAddEdge = "add_edge";
    internal const string GraphNoEdges = "no_edges";
    internal const string GraphDelVertex = "del_vertex";
    internal const string GraphNoVertices = "no_vertices";
    internal const string GraphStrong = "strong_components";
    internal const string GraphCondense = "condensation";
    internal const string GraphVertex = "vertex";
    internal const string GraphHasPath = "has_path";
    internal const string GraphGetShort = "get_short_path";
    internal const string GraphBadEdge = "bad_edge";
    internal const string GraphBadVertex = "bad_vertex";
    internal const string GraphFoldVertices = "fold_vertices";
    internal const string GraphPut = "put";
    internal const string GraphMaps = "maps";
    internal const int FoldArity = 3;
    internal const int VertexCount = 64;

    internal static readonly (string Module, string Function, int Arity)[] Private =
    [
        (M.Name_graph, "new_1", 2),
        (M.Name_graph, "new_vertex_id", 1),
        (M.Name_graph, "do_add_edge", 4),
        (M.Name_graph, "edge_map_add", 3),
        (M.Name_graph, "acyclic_add_edge", 4),
        (M.Name_graph, "edge_map_del", 3),
        (M.Name_graph, "del_edges", 4),
        (M.Name_graph, "has_edge_1", 3),
        (M.Name_graph, "has_path_1", 4),
        (M.Name_graph, "del_path_edges", 2),
        (M.Name_graph, "one_path", 8),
        (M.Name_graph, "spath", 4),
        (M.Name_graph, "follow_path", 3),
        (M.Name_graph, "queue_out_neighbours", 3),
        (M.Name_graph, "revpreorders", 2),
        (M.Name_graph, "revpreorders", 3),
        (M.Name_graph, "revpreorders", 4),
        (M.Name_graph, "pretraverse", 6),
        (M.Name_graph, "pretraverse_1", 6),
        (M.Name_graph, "posttraverse", 4),
        (M.Name_graph, "in", 3),
        (M.Name_graph, "out", 3),
        (M.Name_graph, "inout", 3),
        (M.Name_graph, "remove_singletons", 3),
        (M.Name_graph, "is_reflexive_vertex", 2),
        (M.Name_graph, "subgraph_opts", 3),
        (M.Name_graph, "subgraph_opts", 5),
        (M.Name_graph, "subgraph", 4),
        (M.Name_graph, "subgraph_vertex", 4),
        (M.Name_graph, "subgraph_edge", 3),
        (M.Name_graph, "condense", 5),
        (M.Name_graph, "-del_vertex/2-fun-0-", 2),
        (M.Name_graph, "-del_vertex/2-fun-1-", 2),
        (M.Name_graph, "-source_vertices/1-fun-0-", 4),
        (M.Name_graph, "-sink_vertices/1-fun-0-", 4),
        (M.Name_graph, "-del_edges/2-fun-0-", 2),
        (M.Name_graph, "-no_edges/1-fun-0-", 3),
        (M.Name_graph, "-edges/1-fun-0-", 3),
        (M.Name_graph, "-queue_out_neighbours/3-fun-0-", 2),
        (M.Name_graph, "-arborescence_root/1-fun-0-", 3),
        (M.Name_graph, "-condensation/1-fun-1-", 2),
        (M.Name_graph, "-condensation/1-fun-2-", 5),
        (M.Name_graph, "-revpreorders/4-fun-0-", 5),
        (M.Name_graph, "-subgraph/4-fun-0-", 4),
        (M.Name_graph, "-subgraph/4-fun-2-", 4),
        (M.Name_graph, "-condense/5-fun-0-", 3),
        (M.Name_graph, "-condense/5-fun-1-", 4),
        (M.Name_graph, "-condense/5-fun-2-", 5),
        (M.Name_graph, "-condensation/1-fun-0-", 3),
        (M.Name_graph, "-subgraph/4-fun-1-", 3),
        (M.Name_prettypr, "mktext", 1),
        (M.Name_prettypr, "words", 1),
        (M.Name_prettypr, "words", 3),
        (M.Name_prettypr, "words_1", 3),
        (M.Name_prettypr, "mksep", 3),
        (M.Name_prettypr, "layout", 1),
        (M.Name_prettypr, "layout", 3),
        (M.Name_prettypr, "indent", 2),
        (M.Name_prettypr, "flatrev", 2),
        (M.Name_prettypr, "flatrev", 3),
        (M.Name_prettypr, "rewrite", 2),
        (M.Name_prettypr, "nil", 0),
        (M.Name_prettypr, "hspace", 0),
        (M.Name_prettypr, "union", 2),
        (M.Name_prettypr, "fit", 1),
        (M.Name_prettypr, "enter_sep", 4),
        (M.Name_prettypr, "expand_sep", 3),
        (M.Name_prettypr, "expand_par", 3),
        (M.Name_prettypr, "horizontal", 1),
        (M.Name_prettypr, "vertical", 1),
        (M.Name_prettypr, "foldr1", 2),
        (M.Name_prettypr, "string", 1),
        (M.Name_prettypr, "null_string", 1),
        (M.Name_prettypr, "concat", 2),
        (M.Name_prettypr, "string_chars", 1),
        (M.Name_prettypr, "width", 1),
        (M.Name_prettypr, "is_empty_string", 1),
        (M.Name_prettypr, "strwidth", 1),
        (M.Name_prettypr, "strwidth", 2),
        (M.Name_prettypr, "-horizontal/1-fun-0-", 2)
    ];
}
