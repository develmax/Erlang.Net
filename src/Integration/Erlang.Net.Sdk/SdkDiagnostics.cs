internal static class SdkDiagnostics
{
    internal const string MissingBeam = "OTP export requires a BEAM image for ";
    internal const string InvalidResource = "Invalid or duplicate OTP export resource: ";
    internal const string Override = "Expected a unique application module override with Clr or Beam: ";
    internal const string Entry = "ErlangEntryPoint must specify module:function/0 or module:function/1.";
    internal const string Settings = "Expected Exe or Library and a Clr or Beam default.";
    internal const string Module = "Invalid or duplicate Erlang module filename: ";
    internal const string Backend = "Expected Clr, Beam or Both with a Clr or Beam default for ";
    internal const string Build = "error ERLSDK001: ";
}
