namespace Erlang.Tests;

internal static class UnevenSequenceNames
{
    internal const string Physical = "runtime/lists-sequence-uneven-steps-initial-and-final-ownership";
    internal const string Module = "seq_fraction";
    internal const string Source = ".seq_fraction.erl";
    internal const string Image = ".seq_fraction.beam";
    internal const string SourceDigest = "ADF8ED2DC4CF05282A4B80344455CD1854289C329CD8FC85108EC806AD913EDB";
    internal const string ImageDigest = "6AE9EEDC64520E1DF65E3C05C57E019045F6094042D6D36D31B6A3059E2E9EE4";

    // SHA-256 of the complete uncompressed ETF returned at both +S 1:1 and +S 2:2.
    internal static readonly (string Name, string Digest)[] Profiles =
    [
        ("aligned_zero", "C95A77FD5C90A9BF26122635B1F88E9B0BC57ECEB7021BBEA1C6F015668ED29E"),
        ("aligned_value", "BBDC6C0B4685DB4F81373F067529D15AE8283363CF61C073323DAED3F7A566D9"),
        ("small_tail", "18685EF3BD6C38A433DFC237DFF4929CB25ED8CDE967D81AF203076362A19E66"),
        ("big_tail", "D08AD142B684DE170E0CA14BEC6234513DEDFE57090EDC85438D032C412A8245"),
        ("negative_tail", "DBB21DDBAC27ADCDC59EA2324FEB60D035831B834796679BF4E53A32888A7CD3"),
        ("different_width", "83786BE686A406D283C8F60D65E01625F0A18E76ED65B90B043B619CF8A3A4CC"),
        ("opposite_start", "1D3B19F6C3BECC110E33688F75D2DD4AD798E0A3B687CC4F11795DAA7AB2CE70")
    ];
}
