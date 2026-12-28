namespace Erlang.Tests;

internal static class BoxedSequenceNames
{
    internal const string Physical = "runtime/lists-sequence-integer-fragments-ranges-growth-and-boundaries";
    internal const string Module = "seq_big";
    internal const string Source = ".seq_big.erl";
    internal const string Image = ".seq_big.beam";
    internal const string SourceDigest = "FAC9E1853B5B623F1C1E05F8D0C5F2837D5B50947249317CC1C638E0BE2A9DAF";
    internal const string ImageDigest = "9858A72EFF2EF03CF0591B2C3D2C859B8B4DFE3FFFB6A2C76D0198A74CCB8BDB";

    // Twenty-four before/after snapshots with endpoint checks in each profile.
    internal static readonly (string Name, string Digest)[] Profiles =
    [
        ("small", "85D9121710430F0ECE8CB0D79D46DA79E9C2F49AE0DB873116CD87A71F47F955"),
        ("up", "9B530F2669F270571CB8C944790C74E220AE9F8ACB372CE729663294B2B3BFA3"),
        ("down", "CEC1B9047FCBDB58A6929F1C92A7F170DFD62F162FE2F3FC81C164E4AF186F48"),
        ("multiply", "C95A77FD5C90A9BF26122635B1F88E9B0BC57ECEB7021BBEA1C6F015668ED29E"),
        ("negative", "66F7BAD14B9CDF1B490E4F37F9EEDE062198945B1DEADC56B01C1F98597250E5"),
        ("positive_edge", "B1E17AF7BAA35FE1B53AF286EB177F7D3B27F9BC5D9FE729D163E679707BBDB4"),
        ("negative_edge", "3E4DBEAF73E77B1A46C46D9BAAEF48C88E2FC285A0E4373AC057ED869ED0E5FF"),
        ("same", "09BEF66CA45984E94D4F34918FB4082970CC5C346BA546ED31F6AEBD7B6EACE0")
    ];
}
