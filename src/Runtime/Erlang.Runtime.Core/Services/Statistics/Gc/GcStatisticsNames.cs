namespace Erlang;

internal static class GcStatisticsNames
{
    internal const string Module = ErlangModuleNames.Module;
    internal const string Helper = "gather_gc_info_result";
    internal const int Arity = 1;
    internal const string ImageResource = "Erlang.Runtime.PinnedOtp.erlang.beam";
    internal const string SourceResource = "Erlang.Runtime.PinnedOtp.erlang.erl";
    internal const string ProvenanceResource = "Erlang.Runtime.PinnedOtp.erlang.provenance.json";
    internal const string ImageSha256 = "42C062D3B7C490DCF06C368384174B0B41731CB4BE43367F80C15302B9FAA757";
    internal const string SourceSha256 = "F9B87350A48D5E0BDDAFC9802C0385F59AC505586008B0CC0045A0CE2480F339";
    internal const string ProvenanceSha256 = "44A9A1C768177CF1DC6765ABAC840A57D1920BF815E2C6F60607F3648B715C3F";
    internal const string Pin = StatisticsTrapNames.Pin;
    internal const string Invalid = "Original GC helper image, participant or invocation identity differs";
    internal const string ProvenanceCommit = "SourceCommit";
}
