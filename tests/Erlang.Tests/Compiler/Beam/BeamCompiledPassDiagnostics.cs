namespace Erlang.Tests;

internal static class BeamCompiledPassDiagnostics
{
    internal static string Digest(string module, string actual, string expected)
        => $"The OTP pass comparison for {module} gave SHA-256 {actual}, expected {expected}.";
}
