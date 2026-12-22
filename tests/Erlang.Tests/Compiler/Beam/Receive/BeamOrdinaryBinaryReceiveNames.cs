namespace Erlang.Tests;

internal static class BeamOrdinaryBinaryReceiveNames
{
    internal const string Test = "runtime/beam/receive525/original-driver-binary-case-before-receive";
    internal const string Resource = "dirty_flags521_driver525.beam";
    internal const string GuestModule = "dirty_flags521_driver";
    internal const string ExpectedSha256 = "2C5A3309AF339E26DEC7C4F309EBDA79C52C5FBED10706380D07E80A75A27E3A";
    internal const string ResourceSeparator = ".";
    internal const string Failure = "Whole genuine original receive525 BEAM admission failed.";
    internal static readonly string[] Dependencies = ["erlang", "lists", "file", "code", "dirty_flags521", GuestModule];
}
