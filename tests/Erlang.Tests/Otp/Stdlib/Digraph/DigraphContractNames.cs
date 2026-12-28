namespace Erlang.Tests;

internal static class DigraphContractNames
{
    internal const string Graph = "digraph";
    internal const string Utilities = "digraph_utils";
    internal const string Runtime = "erlang";
    internal const string Ets = "ets";
    internal const string Lists = "lists";
    internal const string Queue = "queue";
    internal const string Sets = "sets";
    internal const string Metadata = "module_info";
    internal const string GraphImage = "Erlang.Tests.Graph.digraph.beam";
    internal const string UtilityImage = "Erlang.Tests.Graph.digraph_utils.beam";
    internal const string Inputs = "digraph_contract.etf";
    internal const string GraphDigest = "E23C92446D3C663BDD510E90DA00991033D73A3DFB495601BB29858E5E215639";
    internal const string UtilityDigest = "CD94CE35D87EBF130BFC3AC929D675370B16790A6E5588ED39871EA5E2D7350F";
    internal const string InputDigest = "626E270E80D760193B43815F607B72DF0A5CFE9167FAAC15A87F0CCAE3EDF864";
    internal const string Raw = "raw";
    internal const string Sort = "sort";
    internal const string Store = "store";
    internal const string Info = "info";
    internal const string Memory = "memory";
    internal const string MemoryVerified = "same_table_sum";
    internal const string Owner = "owner";
    internal const string TableName = "name";
    internal const string TableType = "type";
    internal const string Protection = "protection";
    internal const string Cyclicity = "cyclicity";
    internal const string Size = "size";
    internal const string Normal = "normal";
    internal const string Failure = "Directed graph contract differs from OTP 29.2.1";
    internal const string RefusalTest = "otp/digraph-explicit-selection-and-dependency-refusals";
    internal const string ManagedTest = "otp/digraph-and-digraph_utils-managed-only";
    internal const string BeamTest = "otp/digraph-and-digraph_utils-original-beam";
    internal const string MixedTest = "otp/digraph-and-digraph_utils-mixed-selections";
    internal const int Operations = 850;
    internal const int Exceptions = 104;
    internal const int Exports = 52;
    internal const int TimeLimit = 120;
    internal static readonly string[] GraphDependencies = [Runtime, Ets, Lists, Queue];
    internal static readonly string[] UtilityDependencies = [Graph, Runtime, Ets, Lists, Sets];
}
