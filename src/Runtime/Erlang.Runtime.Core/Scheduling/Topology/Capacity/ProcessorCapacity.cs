using System.Numerics;

namespace Erlang;

internal readonly record struct ProcessorCapacity(
    int Configured,
    int Online,
    int Available,
    int Quota
)
{
    internal Term Read(string key)
    {
        int count = key switch
        {
            ProcessorCapacityNames.Configured => Configured,
            ProcessorCapacityNames.Online => Online,
            ProcessorCapacityNames.Available => Available,
            ProcessorCapacityNames.Quota => Quota,
            _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
        };

        return count > 0 ? Term.I(count) : Term.A(ProcessorCapacityNames.Unknown);
    }

    internal static ProcessorCapacity Detect()
    {
        if (OperatingSystem.IsWindows()) return WindowsProcessorInfo.Read();
        if (OperatingSystem.IsLinux()) return LinuxProcessorInfo.Read();

        return default;
    }

    internal static ProcessorCapacity FromWindowsMasks(int configured, ulong active, ulong affinity)
    {
        // OTP 29.2.1 erl_misc_utils.c:90-99,199-208,286-296 uses a
        // processor-group SYSTEM_INFO and DWORD masks, even on Win64.
        int online = Math.Min(configured, BitOperations.PopCount(unchecked((uint)active)));
        int available = Math.Min(online, BitOperations.PopCount(unchecked((uint)affinity)));

        return new ProcessorCapacity(
            configured,
            online,
            available == 0 ? online : available,
            0
        );
    }
}
