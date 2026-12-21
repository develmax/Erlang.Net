using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Erlang;

internal sealed class ReEngineApi : IDisposable
{
    private IntPtr image;
    internal ReConfig411 Config { get; }
    internal ReCompile Compile { get; }
    internal ReRelease411 FreeCode { get; }
    internal ReMatchData411 CreateData { get; }
    internal ReRelease411 FreeData { get; }
    internal ReMatch Match { get; }
    internal ReSetLoops411 SetLoops { get; }
    internal ReGetLoops411 GetLoops { get; }
    internal ReVector411 Vector { get; }
    internal RePatternInfo411 Info { get; }
    internal ReErrorMessage411 Message { get; }
    internal ReSetRestartData411 SetRestart { get; }
    internal ReSetRestartFlags411 SetFlags { get; }
    internal ReRelease411 FreeRestart { get; }
    internal ReSerializeDecode Decode { get; }

    internal ReEngineApi(string admittedImage)
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) throw new PlatformNotSupportedException();
        admittedImage = Path.GetFullPath(admittedImage);
        if (Path.GetFileName(admittedImage) != ReProtocolNames.BeamSmpDll || HashImage(admittedImage) != ReNames.ImageHash)
            throw new InvalidOperationException(ReDiagnosticNames.OriginalRegexEngineImageMismatch);
        string directory = Path.GetDirectoryName(admittedImage)!;

        bool Allowed(string path) => string.Equals(Path.GetDirectoryName(path), directory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetDirectoryName(path), Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase);
        var tpa = ReManagedHost.Capture();
        string[] before = Modules();
        string[] imports = [ReProtocolNames.BeamSmpDll, ReProtocolNames.MSVCP140Dll, ReProtocolNames.VCRUNTIME140Dll, ReProtocolNames.VCRUNTIME1401Dll, ReProtocolNames.KERNEL32Dll, ReProtocolNames.ADVAPI32Dll, ReProtocolNames.USER32Dll, ReProtocolNames.WS232Dll, ReProtocolNames.IPHLPAPIDLL];
        foreach (var path in before.Where(p => imports.Contains(Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)))
            if (!Allowed(path)) throw new InvalidOperationException(ReDiagnosticNames.ForeignRegexNativeDependency);
        if (before.Any(p => Path.GetFileName(p).Equals(ReProtocolNames.BeamSmpDll, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(ReDiagnosticNames.RegexEngineImageAlreadyLoadedSharedOwnershipIsNotImplemented);
        image = ReNative.LoadLibraryExW(admittedImage, IntPtr.Zero, ReNames.LoadFlags);
        if (image == IntPtr.Zero) throw new InvalidOperationException(ReDiagnosticNames.RegexEngineLoadFailed + Marshal.GetLastWin32Error());
        try
        {
            // Only newly loaded native imports require native directories. Managed TPA classification is separately exact-file bound.
            foreach (var path in Modules().Except(before, StringComparer.OrdinalIgnoreCase))
                if (!Allowed(path) && !ReManagedHost.IsBound(tpa, path)) throw new InvalidOperationException(ReDiagnosticNames.UnexpectedRegexDependency);
            Config = Resolve<ReConfig411>(ReExportNames.Pcre2Config8);
            Compile = Resolve<ReCompile>(ReExportNames.Pcre2Compile8);
            FreeCode = Resolve<ReRelease411>(ReExportNames.Pcre2CodeFree8);
            CreateData = Resolve<ReMatchData411>(ReExportNames.Pcre2MatchDataCreateFromPattern8);
            FreeData = Resolve<ReRelease411>(ReExportNames.Pcre2MatchDataFree8);
            Match = Resolve<ReMatch>(ReExportNames.Pcre2Match8);
            SetLoops = Resolve<ReSetLoops411>(ReExportNames.Pcre2SetLoopsLeft8);
            GetLoops = Resolve<ReGetLoops411>(ReExportNames.Pcre2GetLoopsLeft8);
            Vector = Resolve<ReVector411>(ReExportNames.Pcre2GetOvectorPointer8);
            Info = Resolve<RePatternInfo411>(ReExportNames.Pcre2PatternInfo8);
            Message = Resolve<ReErrorMessage411>(ReExportNames.Pcre2GetErrorMessage8);
            SetRestart = Resolve<ReSetRestartData411>(ReExportNames.Pcre2SetRestartData8);
            SetFlags = Resolve<ReSetRestartFlags411>(ReExportNames.Pcre2SetRestartFlags8);
            FreeRestart = Resolve<ReRelease411>(ReExportNames.Pcre2FreeRestartData8);
            Decode = Resolve<ReSerializeDecode>(ReExtendedNames.SerializeDecode);
            if (ReadConfig(ReNativeConstants.Unicode) != 1 || ReadConfig(ReNativeConstants.CompiledWidths) != 0 || Version() != ReProtocolNames.EngineVersion) throw new InvalidOperationException(ReDiagnosticNames.UnexpectedOriginalRegexConfiguration);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static string HashImage(string path)
    {
        using var stream = File.OpenRead(path);

        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string[] Modules() => Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Select(p => Path.GetFullPath(p.FileName)).ToArray();

    private T Resolve<T>(string name) where T : Delegate
    {
        var pointer = ReNative.GetProcAddress(image, name);
        if (pointer == IntPtr.Zero || !ReNative.GetModuleHandleExW(ReNativeConstants.ExportOwnerFlags, pointer, out var owner) || owner != image)
            throw new InvalidOperationException(ReDiagnosticNames.MissingForwardedRegexExport + name);

        return Marshal.GetDelegateForFunctionPointer<T>(pointer);
    }

    internal uint ReadConfig(uint item)
    {
        using var buffer = new ReBuffer(new byte[sizeof(uint)]);
        if (Config(item, buffer.Pointer) != 0) throw new InvalidOperationException(ReDiagnosticNames.RegexConfigFailed);

        return unchecked((uint)Marshal.ReadInt32(buffer.Pointer));
    }

    internal string Version()
    {
        using var buffer = new ReBuffer(new byte[ReNativeConstants.VersionBufferBytes]);
        if (Config(ReNativeConstants.Version, buffer.Pointer) < 0) throw new InvalidOperationException(ReDiagnosticNames.RegexVersionFailed);

        return Marshal.PtrToStringUTF8(buffer.Pointer)!;
    }

    public void Dispose()
    {
        var owned = Interlocked.Exchange(ref image, IntPtr.Zero);
        if (owned != IntPtr.Zero && !ReNative.FreeLibrary(owned)) throw new InvalidOperationException(ReDiagnosticNames.RegexEngineUnloadFailed);
    }
}
