namespace Erlang.Tests;

internal static class SharingOtpTestNames
{
    internal const string Owners = "runtime/sharing-otp/only-sharing-and-graph";
    internal const string Snapshot = "runtime/sharing-otp/initial-values-and-snapshots";
    internal const string Aliasing = "runtime/sharing-otp/alias-propagation";
    internal const string Extraction = "runtime/sharing-otp/double-extraction";
    internal const string Merging = "runtime/sharing-otp/forward-and-merge";
    internal const string Arguments = "runtime/sharing-otp/input-structure-and-meet";
    internal const string NonMap = "runtime/sharing-otp/map-size-guard-fallthrough";
    internal const string Calls = "runtime/sharing-otp/call-result-and-phi";
    internal const string Liveness = "runtime/sharing-otp/pruning-algorithms";
    internal const string Depth = "runtime/sharing-otp/predecessor-depth-limit";
    internal const string Failure = "Unexpected compiler sharing state or failure.";
    internal const string New = "new";
    internal const string Variable = "b_var";
    internal const string Unique = "unique";
    internal const string Aliased = "aliased";
    internal const string Unknown = "no_info";
    internal const string Broken = "broken";
    internal const string TooDeep = "too_deep";
    internal const string Add = "add_var";
    internal const string GetStatus = "get_status";
    internal const string SetStatus = "set_status";
    internal const string Derive = "derive_from";
    internal const string Embed = "embed_in";
    internal const string Extract = "extract";
    internal const string Merge = "merge";
    internal const string Forward = "forward_status";
    internal const string Initialize = "initialize_in_args";
    internal const string Meet = "meet_in_args";
    internal const string MergeArgs = "merge_in_args";
    internal const string SetCall = "set_call_result";
    internal const string Phi = "phi";
    internal const string Prune = "prune";
    internal const string PruneByAdd = "prune_by_add";
    internal const string Size = "size";
    internal const string Variables = "variables";
    internal const int Selected = 8;
    internal const int Public = 19;
    internal const int GraphEntries = 63;
    internal const int Dependencies = 6;
    internal const int Counter = 101;
    internal const int DeepChain = 33;
}
