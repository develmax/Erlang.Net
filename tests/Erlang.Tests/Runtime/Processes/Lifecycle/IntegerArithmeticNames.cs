namespace Erlang.Tests;

internal static class IntegerArithmeticNames
{
    internal const string Physical = "runtime/beam/integer-arithmetic-fragments-before-during-after-fullsweep";
    internal const string Failure = "Unexpected integer arithmetic result or placement.";
    internal const string Module = "integer_arithmetic";
    internal const string Source = ".integer_arithmetic.erl";
    internal const string Image = ".integer_arithmetic.beam";
    internal const string SourceDigest = "C935AC84E6E2BE98F7974907754BAAE582E2EF1DD60EE5A0ADDA54C6A48CB951";
    internal const string ImageDigest = "BC15F111A7A18B024F36B08A4F713A0D1F33374999750CCEEA788534EE7DEEE3";

    // SHA-256 over the complete ETF list. Each of the 30 or 32 workers contributes
    // its initial snapshot, live result snapshot, post-collection state and value.
    internal static readonly (string Name, string Digest)[] Profiles =
    [
        ("add", "51B6B772A421143C6EF58C373CEC788C2CF74A56C8B8096CD51906CB0EFA3CE1"),
        ("subtract", "DB35ED00F70EECC4992A72ACAFC7CDB87D4A59298522D8CC51D59BD96D9A0BB4"),
        ("multiply", "0392D92F356C55BFB59CD1E7E1D0284A8EED3CE01F3B7B7F3750FC229389A433"),
        ("quotient", "5A8163A4B7A94007DE645147175395139FF932720373C5F7AA78C8F248E756AC"),
        ("remainder", "A47215AD125DF1E63B4A8F7D24AA60AC1807C5C7F5A026B757C7CD7611C01474"),
        ("bit_and", "88224D097B0240300C4CC83EE6D537986EE88333E721DE4E6006B5F1BCF908C8"),
        ("bit_or", "6F987340F6EC6A19F5D72EE361A95E534C57B60D03124B23586168C99E573F06"),
        ("bit_xor", "E80DF65AB2FCBF135DBD46B73C43D614A31D251CAAC07730663FEE49D95CA9CC")
    ];
}
