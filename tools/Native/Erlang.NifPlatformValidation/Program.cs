using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using Erlang;

if (args is ["--resource-guest"])
{
    try
    {
        await NativeResourceGuestChecks.Run();
    }
    catch (Exception error)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = false, Error = error.ToString() }));
        Environment.ExitCode = 1;
    }

    return;
}

if (args is ["--resource-image", var resourceBeam, var resourceLibrary, var resourceOutput])
{
    try
    {
        await NifResourceImageChecks.Run(resourceBeam, resourceLibrary, resourceOutput);
    }
    catch (Exception error)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = false, Error = error.ToString() }));
        Environment.ExitCode = 1;
    }

    return;
}

if (args is ["--resource-storage"])
{
    try
    {
        await NativeResourceStorageChecks.Run();
    }
    catch (Exception error)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = false, Error = error.ToString() }));
        Environment.ExitCode = 1;
    }

    return;
}

if (args is ["--word-storage"])
{
    try
    {
        await NativeWordStorageChecks.Run();
    }
    catch (Exception error)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = false, Error = error.ToString() }));
        Environment.ExitCode = 1;
    }

    return;
}

if (args is ["--windows-entry", var nativeEntryPath])
{
    NifPlatformWindowsEntryChecks.Run(nativeEntryPath);

    return;
}

if (args is ["--runtime-gate"])
{
    await NifPlatformRuntimeGateChecks.Run();

    return;
}
if (args is ["--windows-adapter", var adapterPath, var probePath])
{
    try
    {
        WindowsAdapterChecks.Run(Path.GetFullPath(adapterPath), Path.GetFullPath(probePath));
        WindowsAdapterChecks.VerifyRuntimeBinding();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            Passed = true,
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            PointerBytes = IntPtr.Size,
            ManagedVariadicArgumentsVerified = true,
            RuntimeNifExecuted = false
        }));
    }
    catch (Exception error)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = false, Error = error.ToString() }));
        Environment.ExitCode = 1;
    }

    return;
}

if (args is ["--abi-layout", var abiLayout])
{
    NifPlatformAbiChecks.Run(abiLayout);

    return;
}

if (args is ["--image", var beam, var library, var imageOutput])
{
    try
    {
        await NifPlatformImageChecks.Run(beam, library, imageOutput);
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = true, Architecture = RuntimeInformation.ProcessArchitecture.ToString(), Runtime = RuntimeInformation.FrameworkDescription, OperatingSystem = RuntimeInformation.OSDescription, PointerBytes = IntPtr.Size, ProcessHost = NifNativePortableUnixApi.IsProcessHost }));
    }
    catch (Exception error)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = false, Error = error.ToString() }));
        Environment.ExitCode = 1;
    }

    return;
}

var results = new List<object>();
int failed = 0;
void Check(string name, Action test)
{
    try
    {
        test();
        results.Add(new { Name = name, Passed = true });
    }
    catch (Exception error)
    {
        failed++;
        results.Add(new { Name = name, Passed = false, Error = error.ToString() });
    }
}

Check(
    "platform-admission",
    () =>
{
    foreach (Architecture architecture in new[] { Architecture.X64, Architecture.Arm64 })
    {
        if (!NifNativePlatformPolicy.Supports(
            true,
            false,
            architecture,
            8
        )
            || !NifNativePlatformPolicy.Supports(
                false,
                true,
                architecture,
                8
            ))
            throw new InvalidOperationException(NifPlatformValidationDiagnostics.RejectedTarget);
    }
    if (!NifNativePlatformPolicy.Supports(
        true,
        false,
        Architecture.X86,
        4
    )
        || NifNativePlatformPolicy.Supports(
            false,
            true,
            Architecture.Arm,
            4
        )
        || NifNativePlatformPolicy.Supports(
            false,
            false,
            Architecture.X64,
            8
        ))
        throw new InvalidOperationException(NifPlatformValidationDiagnostics.UnsupportedAbi);
}
);

Check(
    "entry-layout",
    () =>
{
    if (Marshal.SizeOf<NifNativeAbiEntry>() != NifNativeAbi.EntryBytes
        || Marshal.SizeOf<NifNativeAbiFunction>() != NifNativeAbi.FunctionBytes
        || Marshal.SizeOf<NifNativeBinaryDescriptor>() != NifNativeAbi.BinaryDescriptorBytes
        || Marshal.SizeOf<NifNativeBridgeTable>() != NifNativeAbi.BridgeTableBytes)
        throw new InvalidOperationException(NifPlatformValidationDiagnostics.LayoutMismatch);
}
);

Check(
    "elf-capsule-machine",
    () =>
{
    foreach (Architecture architecture in new[] { Architecture.X64, Architecture.Arm64 })
    {
        byte[] capsule = NifNativeElfCapsule.Create(architecture, "/bridge.so"u8.ToArray(), "/nif.so"u8.ToArray());
        ushort expected = architecture == Architecture.Arm64
            ? NifNativeCapsuleLayout.Arm64Machine : NifNativeCapsuleLayout.X64Machine;
        if (BinaryPrimitives.ReadUInt16LittleEndian(capsule.AsSpan(18, 2)) != expected
            || BinaryPrimitives.ReadUInt64LittleEndian(capsule.AsSpan(112, 8)) != (ulong)Environment.SystemPageSize)
            throw new InvalidOperationException(NifPlatformValidationDiagnostics.InvalidElfProfile);
    }
    try
    {
        NifNativeElfCapsule.Create(Architecture.Arm, "/bridge.so"u8.ToArray(), "/nif.so"u8.ToArray());
        throw new InvalidOperationException(NifPlatformValidationDiagnostics.UnsupportedArchitecture);
    }
    catch (PlatformNotSupportedException)
    {
    }
}
);

Check(
    "host-loader-missing-file",
    () =>
{
    try
    {
        NifNativePlatformLoader.OpenNifLibrary(null, Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".so"), false);
        throw new InvalidOperationException(NifPlatformValidationDiagnostics.MissingLibrary);
    }
    catch (NifNativeLoadStageException)
    {
    }
}
);

if (OperatingSystem.IsWindows() && args.Length > 0)
{
    string adapter = Path.GetFullPath(args[0]);
    Check("windows-native-variadic-adapter", () => WindowsAdapterChecks.Run(adapter));
    Check("windows-runtime-native-slot", WindowsAdapterChecks.VerifyRuntimeBinding);
}
else if (!OperatingSystem.IsWindows() && args.Length > 0)
{
    Check("unix-native-callbacks-and-vm-ownership", () => UnixBridgeChecks.Run(args[0]).GetAwaiter().GetResult());
    Check("unix-managed-default-symbol-scope", UnixBridgeChecks.VerifyDefaultSymbolScope);
}

string report = JsonSerializer.Serialize(
    new
    {
        Host = RuntimeInformation.RuntimeIdentifier,
        Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        LinuxNamespace = NifNativePlatformPolicy.UseLinuxNamespace,
        CrossPlatformExecutionProven = false,
        Runtime = RuntimeInformation.FrameworkDescription,
        OperatingSystem = RuntimeInformation.OSDescription,
        PointerBytes = IntPtr.Size,
        Results = results
    },
    new JsonSerializerOptions { WriteIndented = true }
);
Console.WriteLine(report);
Environment.ExitCode = failed == 0 ? 0 : 1;
