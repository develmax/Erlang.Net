namespace Erlang.Tests;

internal static class IntegerDivisionPairNames
{
    internal const string Physical = "runtime/beam/integer-div-rem-pair-results-and-fragments";
    internal const string Boundaries = "runtime/beam/integer-div-rem-pair-errors-and-overrides";
    internal const string Observers = "runtime/beam/integer-div-rem-pair-lines-collection-saved-calls-trace";
    internal const string Failure = "Unexpected paired division dispatch, result or lifetime.";
    internal const string Line = "line";
    internal const string Divide = "div";
    internal const string Modulo = "rem";
    internal const string Module = "integer_div_pair";
    internal const string Source = ".integer_div_pair.erl";
    internal const string Image = ".integer_div_pair.beam";
    internal const string Quotient = "quotient";
    internal const string Remainder = "remainder";
    internal const string LinesQ = "lines_q";
    internal const string LinesR = "lines_r";
    internal const string UsesQ = "uses_q";
    internal const string UsesR = "uses_r";
    internal const string Separate = "separate";
    internal const string SourceDigest = "64FC4167D1E2E7362744C9C2B78DB3C18DFD24BEADCDC4097F341371AEAC4088";
    internal const string ImageDigest = "B29C1CB137538C7A0F4F022E3FA04322CD2EA44461A3EBC0C5EC56E33DCFA61C";

    // SHA-256 of the complete uncompressed ETF at +S 1:1 and +S 2:2.
    internal static readonly (string Name, string Digest)[] Profiles =
    [
        (Quotient, "8779E41C89760EFD944145589AB5793D6CFFA5D4106F56E2D182DE1F7685A9E8"),
        (Remainder, "4FB265635BBE5232642CEC15A290020EFE4B78B8D6E787323E20CD36FCEEB2D8"),
        (LinesQ, "8779E41C89760EFD944145589AB5793D6CFFA5D4106F56E2D182DE1F7685A9E8"),
        (LinesR, "4FB265635BBE5232642CEC15A290020EFE4B78B8D6E787323E20CD36FCEEB2D8"),
        (UsesQ, "21D9D078DF1913D012D2E1645956D7C4A3E13989453B44FB6887EC053ABE574A"),
        (UsesR, "6979723CAFBE43213651D8A4545D3C5DFCC33D4D8DB2BAF1F8C5D6799369796A"),
        (Separate, "C1C482E28ED132FBCD4AEAA30542EDAC543316A502EB0C444FC928A607623E8F")
    ];
}
