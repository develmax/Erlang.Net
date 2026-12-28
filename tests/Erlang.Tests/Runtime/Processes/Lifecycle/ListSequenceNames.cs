namespace Erlang.Tests;

internal static class ListSequenceNames
{
    internal const string Values = "runtime/lists-sequence-managed-values-errors-and-source-sites";
    internal const string Owned = "runtime/lists-sequence-managed-mfa-copying-detached-results-and-limit";
    internal const string Live = "runtime/lists-sequence-beam-caller-managed-live-generations";
    internal const string Edges = "runtime/lists-sequence-beam-caller-managed-errors-limit-and-cancel";
    internal const string Sites = "runtime/lists-sequence-beam-caller-managed-source-locations-and-reductions";
    internal const string SitesModule = "seq_sites";
    internal const string SitesSource = ".seq_sites.erl";
    internal const string SitesImage = ".seq_sites.beam";
    internal const string SitesSourceDigest = "750E2ADE882C3774DD12F70B3697CD75B2853E06BA91D59C9FA780FE3A26F0AA";
    internal const string SitesImageDigest = "6048FC93010F4CF6CEC990CBA029C6B3F07F66F9DD4FB4798C72DF8D39824A1D";
    internal const string Calls = "calls";
    internal const int Headroom = 17731;
    internal const string Failure = "Unexpected lists:seq result or heap ownership.";
    internal const string Function = "seq";
    internal const string ListsFile = "lists.erl";
    internal const string Formatter = "erl_stdlib_errors";
    internal const string ErrorInfo = "error_info";
    internal const string ModuleKey = "module";
    internal const string Worker = "lists_seq_caller";
    internal const string Portable = "portable";
    internal const string OwnedList = "OwnedStorage506";
    internal const string OwnedInteger = "OwnedStorage559";
    internal const int Magnitude = 84;
    internal const int MaximumHeap = 610;
    internal const int LongSequence = 8192;
    internal const string Module = "seq_probe";
    internal const string Run = "run";
    internal const string Source = ".seq_probe.erl";
    internal const string Image = ".seq_probe.beam";
    internal const string SourceDigest = "DEA31016F36E093057F44E7069081C70DD5F918532347DAE33D24BAD7312BA5C";
    internal const string ImageDigest = "A327E02B9B05EA7A48F6D5025B1296397E76118E9BE5BAD4D83245FE17588B46";

    // SHA-256 of each uncompressed term_to_binary/1 result on both
    // OTP-29.2.1 Windows x64 +S 1:1 and +S 2:2. Includes every live row.
    internal static readonly (string Name, string Digest)[] SourceChecks =
    [
        (Calls, "C43A63F764CBD83209F1897F0C201DA8A767E602B06670D996B7FBEED63AB9CA"),
        ("sites", "3AF3DD328F0FBBE8309C466D234B3FDCDD28C48FC0C3819E856579748E7EDFD6")
    ];

    internal static readonly (string Name, string Digest)[] Generations =
    [
        ("up", "384DD70464D4C14274601AF707F000578056FBCD94206048B5E9BFA6AE0A7F88"),
        ("down", "5FAD5D3111D95CBB6A5DE5FD874CCDA5BDF505158D7A3C78FC613390EC5E0C09"),
        ("step", "758B2FA704FC005BF18575DBEA44ACC62B9F07FD8EFF96F0AD540F0AAD8C6AC0")
    ];

    internal static readonly (string Name, string Digest)[] Boundaries =
    [
        ("boundaries", "3EF87BD3FABF583F40E6300EB83AC8FC7F0EF82C3A271BBB2B10BF4A9B669894"),
        ("errors", "2BA781433E7BC32C0381D473D6A2B9705A3E11C81049B01499CA0F062C3272E2"),
        ("limit", "8C893D7A19EBF8CEEB926898B79C7F76818A107F8B615011E2E0C67BBA86C0F8"),
        ("cancel", "42FDD352057EA28B405D66028D4E23D748341CECC1D49590A84B326D7900C3CC")
    ];
}
