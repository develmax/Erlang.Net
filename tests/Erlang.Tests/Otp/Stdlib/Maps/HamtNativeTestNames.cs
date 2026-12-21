namespace Erlang.Tests;

internal static class HamtNativeTestNames
{
    internal const string Graph = "runtime/hamt430-real-native-children-census-is-map-and-same";
    internal const string Types = "runtime/hamt430-real-word-view-identity-type-protocol-and-errors";
    internal const string Failure = "Actual native HAMT traversal/header protocol differs";
    internal const string Debug = "erts_debug", Internal = "erts_internal", Runtime = "erlang";
    internal const string Info = "map_info", Children = "map_hashmap_children", Type = "term_type", IsMap = "is_map", Same = "same";
    internal const string Node = "hashmap_node", Head = "hashmap", Flat = "flatmap", Leaf = "list", Collision = "tuple";
    internal const string HeapBinary = "heap_binary", SubBinary = "sub_binary";
}
