namespace Erlang;

internal static class StatisticsTrapNames
{
    internal const string SourceCommitProperty = "SourceCommit";

    internal const string Module = "erts_internal";
    internal const string AwaitMicrostates = "await_microstate_accounting_modifications";
    internal const string GatherMicrostates = "gather_microstate_accounting_result";
    internal const string AwaitWallTime = "await_sched_wall_time_modifications";
    internal const string GatherWallTime = "gather_sched_wall_time_result";
    internal const string Resource = "Erlang.Runtime.PinnedOtp.erts_internal.beam";
    internal const string SourceResource = "Erlang.Runtime.PinnedOtp.erts_internal.erl";
    // Both helper images belong to the same authenticated original ERTS bundle.
    internal const string ProvenanceResource = GcStatisticsNames.ProvenanceResource;
    internal const string ImageSha256 = "BD92CC2DBE57A279E14777FAF72EE1D92582E5C5F9C05F8B55265EE9D7F180DB";
    internal const string SourceSha256 = "F63756D5856D3F302B17DDC0994FF3F4B655A9E1BD721D7D23E60F249EC0304E";
    internal const string Pin = "6c3c93a67d57d665c2fe204fcf587cb22eaf328f";
    internal const string InvalidImage = "Original statistics helper image or invocation identity differs";
    internal const string System = "system";
}
