namespace Erlang.Tests;

internal static class EtsBudgetNames
{
    internal const string Prefix = "runtime/ets-budget/";
    internal const string Module = "ets_budget";
    internal const string Source = ".ets_budget.erl";
    internal const string Image = ".ets_budget.beam";
    internal const string SourceDigest = "0E90A2E25CBFD412C51B288A8B6DFC864CA9F9B5881F13C5A7B3B3A1560D0668";
    internal const string ImageDigest = "1EF68E4A842FF0853DF37C707030A5EA87C040BB81825F2CFB7EC8C495D0DEB5";

    // OTP-29.2.1 +S 1:1 and +S 2:2 produced identical ETF for each
    // complete observation, including all results and work counters.
    internal static readonly (string Profile, string Digest)[] Profiles =
    [
        ("hash", "7E5BA59EEDB46CDE6E61D384A8887BC530336D1ED754204BB333D070A3CED45F"),
        ("tree", "43E006029C311F1F85A7D8BA7855D1544B708CD25AC41190F02EDD9871EDFC4C"),
        ("bag", "D19C46E11D5701D185FD5FBE0A96BA932364980936037AD0EF14D08ED94811F6"),
        ("compiled", "E32B67247488DA453D73FD501740E54773750A7473228DF0BD33019342682E2D"),
        ("segments", "B152973FA30133D01AD2973E6ABD9505B7FE5598A9BA5D11B4A004CDC27CF2F1")
    ];
}
