using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Erlang;

internal static class RuntimeManagedObjectExtent
{
    private static readonly Lazy<Func<object, nuint>> Reader = new(CreateReader);

    internal static nuint Measure(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        nuint raw = Reader.Value(value);

        return checked((raw + ManagedObjectExtentNames.HeaderBytes + ManagedObjectExtentNames.AlignmentMask)
            & ~ManagedObjectExtentNames.AlignmentMask);
    }

    private static Func<object, nuint> CreateReader()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64
            || IntPtr.Size != ManagedObjectExtentNames.PointerBytes)
            throw new PlatformNotSupportedException(ManagedObjectExtentNames.UnadmittedRuntime);

        string coreLib = typeof(object).Assembly.Location;
        if (string.IsNullOrEmpty(coreLib))
            throw new PlatformNotSupportedException(ManagedObjectExtentNames.UnadmittedRuntime);

        string clr = Path.Combine(Path.GetDirectoryName(coreLib)!, ManagedObjectExtentNames.ClrFile);
        if (!Matches(coreLib, ManagedObjectExtentNames.CoreLibHash)
            || !Matches(clr, ManagedObjectExtentNames.ClrHash))
            throw new PlatformNotSupportedException(ManagedObjectExtentNames.UnadmittedRuntime);

        MethodInfo? method = typeof(RuntimeHelpers).GetMethod(
            ManagedObjectExtentNames.RawMethod,
            BindingFlags.Static | BindingFlags.NonPublic,
            [typeof(object)]);

        if (method is null || !method.IsAssembly || !method.IsStatic || method.ReturnType != typeof(nuint)
            || method.MetadataToken != ManagedObjectExtentNames.RawMethodToken)
            throw new PlatformNotSupportedException(ManagedObjectExtentNames.UnadmittedRuntime);

        return method.CreateDelegate<Func<object, nuint>>();
    }

    private static bool Matches(string path, string expected)
    {
        using var input = File.OpenRead(path);

        return Convert.ToHexString(SHA256.HashData(input)) == expected;
    }
}
