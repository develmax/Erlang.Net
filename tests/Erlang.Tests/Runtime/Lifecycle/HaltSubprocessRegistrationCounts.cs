namespace Erlang.Tests;

internal static class HaltSubprocessRegistrationCounts
{
    // The source host exposes five application and six application_controller entry points.
    public const int DefaultCoreAndOtp = 733 + 5 + 6;
    public const int WithOptionalIo = DefaultCoreAndOtp + 2;
}
