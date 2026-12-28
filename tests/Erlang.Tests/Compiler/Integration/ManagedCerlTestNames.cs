namespace Erlang.Tests;

internal static class ManagedCerlTestNames
{
    internal const string Selection = "runtime/managed-cerl/owner-and-dependencies";
    internal const string Nodes = "runtime/managed-cerl/literals-annotations-and-tree-round-trip";
    internal const string Patterns = "runtime/managed-cerl/map-folding-and-pattern-order";
    internal const string Spelling = "runtime/managed-cerl/quoting-and-binary-size";
    internal const string Errors = "runtime/managed-cerl/record-and-inlined-continuations";
    internal const string Concurrent = "runtime/managed-cerl/concurrent-skeleton-folds";
    internal const string Failure = "Managed Core Erlang syntax contract failed.";
    internal const string CompilerGenerated = "compiler_generated";
    internal const string Tail = "tail";
    internal const string Pair = "cons";
    internal const string TupleType = "tuple";
    internal const string Map = "map";
    internal const string MetaMarker = "meta_var";
    internal const string AtomText = "a'b";
    internal const string EscapedAtom = "'a\\'b'";
    internal const string SourceText = "\"\\\n\u0001\u0080€";
    internal const string EscapedText = "\"\\\"\\\\\\n\\001\\200€\"";
    internal const string EscapedSpace = "$\\s";
    internal const int UnicodeRune = 0x1F64F;
    internal const string BinaryType = "binary";
    internal const string AllSize = "all";
    internal const string FileKey = "file";
    internal const string LineKey = "line";
    internal const string Source = "cerl.erl";
    internal const string Invalid = "bad";
    internal const string InvalidRecord = "badrecord";
    internal const int Exports = 267;
    internal const int Workers = 4;
    internal const int ListSize = 512;
}
