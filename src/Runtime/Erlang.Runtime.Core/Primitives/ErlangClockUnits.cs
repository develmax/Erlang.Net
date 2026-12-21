using System.Diagnostics;
using System.Numerics;

namespace Erlang;

internal static class ErlangClockUnits
{
    internal static long NativeFrequency => OperatingSystem.IsWindows()
        ? Stopwatch.Frequency >= ErlangClockUnitParameters.MinimumWindowsQpcFrequency
            && Stopwatch.Frequency < ErlangClockUnitParameters.MaximumWindowsQpcFrequencyExclusive
            ? Stopwatch.Frequency
            : ErlangClockUnitParameters.WindowsTickCountFrequency
        : ErlangClockParameters.NanosecondsPerSecond;

    internal static long PerformanceFrequency => OperatingSystem.IsWindows()
        ? ErlangClockParameters.NanosecondsPerSecond
        : Stopwatch.Frequency;

    internal static BigInteger PerformanceCounter => ErlangClockState.Floor(
        new BigInteger(Stopwatch.GetTimestamp()) * PerformanceFrequency, Stopwatch.Frequency
    );
}
