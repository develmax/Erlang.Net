namespace Erlang.Tests;

internal static class IntegerIdentityNames
{
    internal const string Identity = "runtime/beam/integer-identities-literal-private-spawn-and-collect";
    internal const string Override = "runtime/beam/integer-identities-opaque-override-is-portable";
    internal const string Failure = "Unexpected integer alias, process transfer or override.";
    internal const string Module = "integer_identity";
    internal const string Source = ".integer_identity.erl";
    internal const string Image = ".integer_identity.beam";
    internal const string SourceDigest = "5291385B5C056ED46EF5E9ACFDB9B5B2AF7282AA96C16131E77229EE761317F7";
    internal const string ImageDigest = "2768C863FFD27152760AA71540E333DEEFD231303301D94D8AB765163D5E7C45";
    internal const string Plus = "+";
    internal const string Minus = "-";
    internal const string Times = "*";
    internal const string OverrideReason = "opaque_integer_callback";
    internal const string Literal = "literal";
    internal static readonly (string Name, string Digest)[] Profiles =
    [
        (Literal, "319F784934ED497310DE56BD8520496F8D01D191C6BEF9610237560359B5C136"),
        ("negative", "39550E6E430BEBF11FAB6597A4DFE06A681346E557927F7F44E594D8AA5FCD59"),
        ("private", "0DDFF7475128BCE0BF7FEC850818BB1D12C7CB5AA901834E4F1D64DEE4A68687"),
        ("dynamic", "319F784934ED497310DE56BD8520496F8D01D191C6BEF9610237560359B5C136")
    ];
}
