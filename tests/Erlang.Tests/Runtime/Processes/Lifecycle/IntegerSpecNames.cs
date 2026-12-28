namespace Erlang.Tests;

internal static class IntegerSpecNames
{
    internal const string CheckPrefix = "runtime/beam/integer-work-match-spec/";
    internal const string Module = "arithmetic_spec";
    internal const string Source = ".arithmetic_spec.erl";
    internal const string Image = ".arithmetic_spec.beam";
    internal const string Ets = "ets";
    internal const string SourceDigest = "A0374B6775270CFB59067C1FA6285E818E655A24D8B23585EDA826CED55CA65F";
    internal const string ImageDigest = "7FC476EBB8952DF8E16C8DB238D2687019C49C35CF78E8FD6209281C1A4D2E19";

    // Compare full OTP-29.2.1 ETF terms, including the reduction counters.
    internal static readonly (string Profile, string Digest)[] Profiles =
    [
        ("test", "71FB3E67B7669D3F3F980C25F579042E30C03E6A56580874AAB499F92DA500EB"),
        ("compiled", "FF47143B9F235976EEC1462457F7E5ED9511B2420692BA5E992B754B30D73AA2"),
        ("set", "83E54E9AA188CD8D56B6F3CD88A474535CB22A0DE9F81AFE9E6F421EE072EA12"),
        ("ordered_set", "2548C11623D35CF4332B5A3A3954128CF2AF2701901F3FB6D30548182B9FE12D")
    ];
}
