using System.Reflection;

namespace Erlang.Tests;

internal static class KnownHostGraphNames
{
    internal const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    internal const string HamtType = "Erlang.HamtBitmapTerm";
    internal const string HeapType = "Erlang.ProcessTermHeap";
    internal const string Storage = "Storage";
    internal const string ChildrenType = "Erlang.NativeMapOwnedRoots";
    internal const string Children = "Children";
    internal const string StoredIdentity = "StoredLocalIdentity";
    internal const string Origin = "ResourceSliceOrigin577";
    internal const string Failure = "Known public DTO graph retained native process/literal storage or changed logical function provenance.";
}
