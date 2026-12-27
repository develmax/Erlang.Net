namespace Erlang;

internal static class RuntimeEtsCarrierParameters
{
    // OTP 29.2.1 on Windows x64. The managed carrier cap bounds retention
    // when just one small row survives a large insert.
    internal const ulong DefaultThreshold = 512 * 1024;
    internal const int MaximumCarrierBytes = 1024 * 1024;
}
