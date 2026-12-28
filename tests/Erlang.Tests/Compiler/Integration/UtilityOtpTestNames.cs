namespace Erlang.Tests;

internal static class UtilityOtpTestNames
{
    internal const string NameAllocation = "runtime/utilities/name-allocation-and-clear";
    internal const string NameMailbox = "runtime/utilities/selective-receive-preserves-unrelated-replies";
    internal const string NameFailure = "runtime/utilities/previous-name-exit-keeps-server-alive";
    internal const string EnvironmentUpdate = "runtime/utilities/immutable-key-replacement";
    internal const string LazyBinding = "runtime/utilities/recursive-self-environment";
    internal const string MapError = "runtime/utilities/invalid-map-size-retains-source-frame";
    internal const string RangeGrowth = "runtime/utilities/seeded-collisions-grow-key-range";
    internal const string DistinctKeys = "runtime/utilities/unique-keys-preserve-input";
    internal const string VersionBranch = "runtime/utilities/branch-and-base";
    internal const string VersionFormat = "runtime/utilities/roundtrip-and-lineage";
    internal const string MalformedVersions = "runtime/utilities/utf8-and-leading-zero";

    internal const string Start = "start";
    internal const string New = "new";
    internal const string Previous = "prev";
    internal const string Current = "curr";
    internal const string All = "all";
    internal const string Clear = "clear";
    internal const string Next = "next";
    internal const string Ok = "ok";
    internal const string Name = "foo";
    internal const string FirstName = "foo1";
    internal const string SecondName = "foo2";
    internal const string NotAReply = "not_a_reply";
    internal const string Missing = "cant get prev of none";
    internal const string Empty = "empty";
    internal const string Bind = "bind";
    internal const string Delete = "delete";
    internal const string Lookup = "lookup";
    internal const string Get = "get";
    internal const string Size = "size";
    internal const string Keys = "keys";
    internal const string Recursive = "bind_recursive";
    internal const string Record = "rec";
    internal const string Minimum = "min";
    internal const string Map = "map";
    internal const string BadMap = "badmap";
    internal const string Invalid = "bad";
    internal const string EnvironmentSize = "env_size";
    internal const string NewKey = "new_key";
    internal const string NewKeys = "new_keys";
    internal const string Branch = "branch";
    internal const string BranchBase = "branch_base";
    internal const string Check = "check";
    internal const string Compare = "compare";
    internal const string Descendant = "descendant";
    internal const string VersionList = "string_to_list";
    internal const string VersionText = "list_to_string";
    internal const string False = "false";
    internal const int FirstKey = 957;
    internal const int SecondKey = 472;
    internal const int GrownKey = 3414;
    internal const int KeyCount = 100;
}
