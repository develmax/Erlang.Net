// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph.erl. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class DigraphNames
{
    internal const string New = "new";
    internal const string Delete = "delete";
    internal const string Info = "info";
    internal const string AddVertex = "add_vertex";
    internal const string DeleteVertex = "del_vertex";
    internal const string DeleteVertices = "del_vertices";
    internal const string Vertex = "vertex";
    internal const string VertexCount = "no_vertices";
    internal const string Vertices = "vertices";
    internal const string Sources = "source_vertices";
    internal const string Sinks = "sink_vertices";
    internal const string AddEdge = "add_edge";
    internal const string DeleteEdge = "del_edge";
    internal const string DeleteEdges = "del_edges";
    internal const string DeletePath = "del_path";
    internal const string Edge = "edge";
    internal const string EdgeCount = "no_edges";
    internal const string Edges = "edges";
    internal const string OutNeighbours = "out_neighbours";
    internal const string InNeighbours = "in_neighbours";
    internal const string OutEdges = "out_edges";
    internal const string InEdges = "in_edges";
    internal const string OutDegree = "out_degree";
    internal const string InDegree = "in_degree";
    internal const string Path = "get_path";
    internal const string Cycle = "get_cycle";
    internal const string ShortPath = "get_short_path";
    internal const string ShortCycle = "get_short_cycle";

    internal const string Cyclic = "cyclic";
    internal const string Acyclic = "acyclic";
    internal const string Cyclicity = "cyclicity";
    internal const string Neighbours = "neighbours";
    internal const string In = "in";
    internal const string Out = "out";
    internal const string VertexCounter = "$vid";
    internal const string EdgeCounter = "$eid";
    internal const string VertexId = "$v";
    internal const string EdgeId = "$e";
    internal const string BadVertex = "bad_vertex";
    internal const string BadEdge = "bad_edge";
    internal const string FirstVariable = "$1";

    internal const string NewVertexId = "new_vertex_id";
    internal const string NewEdgeId = "new_edge_id";
    internal const string InsertVertex = "do_add_vertex";
    internal const string AddCheckedEdge = "do_add_edge";
    internal const string InsertEdge = "do_insert_edge";
    internal const string OtherEdge = "other_edge_exists";
    internal const string AddAcyclic = "acyclic_add_edge";
    internal const string RemoveVertex = "do_del_vertex";
    internal const string RemoveVertices = "do_del_vertices";
    internal const string RemoveEdge = "do_del_edge";
    internal const string RemoveEdges = "do_del_edges";
    internal const string RemoveNeighbours = "do_del_nedges";
    internal const string CollectVertices = "collect_vertices";
    internal const string CollectElements = "collect_elems";
    internal const string FindPath = "one_path";
    internal const string QueueNeighbours = "queue_out_neighbours";
    internal const string Shortest = "spath";

    internal const int VertexTable = 1;
    internal const int EdgeTable = 2;
    internal const int NeighbourTable = 3;
    internal const int CyclicField = 4;
    internal const int SourcePosition = 2;
    internal const int TargetPosition = 3;
}
