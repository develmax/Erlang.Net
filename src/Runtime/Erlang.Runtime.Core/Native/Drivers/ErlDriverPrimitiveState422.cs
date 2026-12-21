using System.Runtime.InteropServices;
namespace Erlang;

internal sealed unsafe partial class ErlDriverPrimitiveServices
{
    [DllImport(ErlDriverPrimitiveNames.Kernel, EntryPoint = "WideCharToMultiByte", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern int EncodeAcp(
        uint page,
        uint flags,
        string text,
        int length,
        nint output,
        int capacity,
        nint replacement,
        nint usedReplacement
    );

    private static long Frequency(int unit) => unit switch
    {
        ErlDriverPrimitiveNames.Second => 1,
        ErlDriverPrimitiveNames.Millisecond => ErlDriverPrimitiveNames.MillisecondsPerSecond,
        ErlDriverPrimitiveNames.Microsecond => ErlDriverPrimitiveNames.MicrosecondsPerSecond,
        ErlDriverPrimitiveNames.Nanosecond => ErlDriverPrimitiveNames.NanosecondsPerSecond,
        _ => 0
    };

    private static long ConvertTime(long value, int from, int to)
    {
        long input = Frequency(from), output = Frequency(to);
        if (input == 0 || output == 0) return ErlDriverPrimitiveNames.TimeError;
        if (output >= input) return unchecked(value * (output / input));
        long denominator = input / output;

        // Preserve the pinned native signed-word arithmetic, including its
        // boundary wrap, rather than silently changing the native ABI result.
        return value >= 0 ? value / denominator : unchecked(value - (denominator - 1)) / denominator;
    }

    private long ReadClock(bool offset, int unit)
        => !schedulerThread() || Frequency(unit) == 0 ? ErlDriverPrimitiveNames.TimeError : host.Clock(offset, unit);

    private int GetNow(nint buffer)
    {
        if (buffer == nint.Zero) return -1;
        long value = host.GetNowMicroseconds();
        long seconds = value / ErlangClockParameters.MicrosecondsPerSecond;
        Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.NowMega), unchecked((int)(seconds / ErlangClockParameters.SecondsPerMegaSecond)));
        Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.NowSeconds), unchecked((int)(seconds % ErlangClockParameters.SecondsPerMegaSecond)));
        Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.NowMicro), unchecked((int)(value % ErlangClockParameters.MicrosecondsPerSecond)));

        return 0;
    }

    private int GetEnvironment(nint key, nint value, nint lengthPointer)
    {
        nuint capacity = checked((nuint)Marshal.ReadInt64(lengthPointer));
        string? text = host.ReadEnvironment(CString(key));
        Marshal.WriteInt64(lengthPointer, 0);
        if (text is null) return -1;
        if (text.Length == 0) return 0;
        if (capacity > (nuint)int.MaxValue || text.Length > (long)capacity * 2 || capacity <= 1) return 1;
        int count = EncodeAcp(
            ErlDriverPrimitiveNames.Acp,
            0,
            text,
            text.Length,
            value,
            checked((int)capacity - 1),
            nint.Zero,
            nint.Zero
        );
        if (count == 0) return Marshal.GetLastPInvokeError() == ErlDriverPrimitiveNames.InsufficientBuffer ? 1 : -1;
        ((byte*)value)[count] = 0;
        Marshal.WriteInt64(lengthPointer, count);

        return 0;
    }

    private void SystemInfo(nint buffer, nuint length)
    {
        if (buffer == nint.Zero || length < (nuint)checked(Field(ErlDriverLayoutNames.SysSmp) + sizeof(int)))
            throw new ArgumentException(ErlDriverPrimitiveNames.InvalidSystemInfo);
        ErlDriverSystemInfo info = host.SystemInfo;
        Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysDriverMajor), ErlDriverPrimitiveNames.DriverMajor);
        Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysDriverMinor), ErlDriverPrimitiveNames.DriverMinor);
        Marshal.WriteIntPtr(buffer, Field(ErlDriverLayoutNames.SysErts), PermanentString(info.ErtsVersion));
        Marshal.WriteIntPtr(buffer, Field(ErlDriverLayoutNames.SysOtp), PermanentString(info.OtpRelease));
        Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysThreads), 1);
        Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysSmp), 1);
        if (length >= (nuint)checked(Field(ErlDriverLayoutNames.SysSchedulers) + sizeof(int)))
        {
            Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysAsync), info.AsyncThreads);
            Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysSchedulers), info.SchedulerThreads);
        }
        if (length >= (nuint)checked(Field(ErlDriverLayoutNames.SysNifMinor) + sizeof(int)))
        {
            Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysNifMajor), info.NifMajorVersion);
            Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysNifMinor), info.NifMinorVersion);
        }
        if (length >= (nuint)checked(Field(ErlDriverLayoutNames.SysDirty) + sizeof(int)))
            Marshal.WriteInt32(buffer, Field(ErlDriverLayoutNames.SysDirty), info.DirtySchedulerSupport ? 1 : 0);
    }
}
