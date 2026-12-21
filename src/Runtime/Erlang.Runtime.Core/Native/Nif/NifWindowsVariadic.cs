using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace Erlang;

internal static unsafe class NifWindowsVariadic
{
    private static readonly object Gate = new();
    private static nint library;
    private static nint tuple;
    private static nint list;
    private static nint snprintf791;
    private static nint setOption;

    internal static nint SetOption
    {
        get
        {
            _ = EnsureRegistered();

            return setOption;
        }
    }

    internal static nint Snprintf791
    {
        get
        {
            _ = EnsureRegistered();

            return snprintf791;
        }
    }

    internal static (nint Tuple, nint List) EnsureRegistered()
    {
        if (AssemblyLoadContext.GetLoadContext(typeof(NifWindowsVariadic).Assembly)?.IsCollectible == true)
            throw new NotSupportedException(NifNativeDiagnostics.BridgeLifetime);
        lock (Gate)
        {
            if (library != 0)
                return (tuple, list);
            string directory = Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location) ?? AppContext.BaseDirectory;
            string path = Path.Combine(directory, NifWindowsVariadicNames.LibraryFile);
            nint candidate;
            try
            {
                candidate = File.Exists(path)
                    ? NativeLibrary.Load(path)
                    : NativeLibrary.Load(NifWindowsVariadicNames.LibraryFile, typeof(ProcessRuntime).Assembly, null);
            }
            catch (DllNotFoundException error)
            {
                throw new DllNotFoundException(NifWindowsVariadicNames.MissingAsset, error);
            }
            bool published = false;
            try
            {
                var register = (delegate* unmanaged[Cdecl]<NifWindowsVariadicTable*, int>)NativeLibrary.GetExport(candidate, NifWindowsVariadicNames.Register);
                nint candidateTuple = NativeLibrary.GetExport(candidate, NifWindowsVariadicNames.Tuple);
                nint candidateList = NativeLibrary.GetExport(candidate, NifWindowsVariadicNames.List);
                nint candidateSnprintf791 = NativeLibrary.GetExport(candidate, NifWindowsVariadicNames.Snprintf791);
                bool hasSetOption = NativeLibrary.TryGetExport(candidate, NifWindowsVariadicNames.SetOption, out nint candidateSetOption);
                if (!hasSetOption && RuntimeInformation.ProcessArchitecture != Architecture.X64)
                    throw new PlatformNotSupportedException(NifWindowsVariadicNames.NativeOptionAsset);
                var table = new NifWindowsVariadicTable
                {
                    Version = NifWindowsVariadicNames.Version,
                    Size = (uint)sizeof(NifWindowsVariadicTable),
                    MaximumTuple = (uint)ErlangTupleLimits.MaximumArity,
                    MaximumList = (uint)Array.MaxLength,
                    Tuple = &NifNativeArrayCallbacks.MakeTuple,
                    List = &NifNativeArrayCallbacks.MakeList,
                    SystemLimit = &RaiseSystemLimit,
                    FormatTerm791 = &NifNativePrintfCallbacks.RenderTerm
                };
                if (register(&table) != 0)
                    throw new InvalidOperationException(NifWindowsVariadicNames.ForeignRegistration);
                // Native callbacks are process-owned and never replaced. Like
                // the existing Linux bridge, no image/env lifetime can free them.
                tuple = candidateTuple;
                list = candidateList;
                snprintf791 = candidateSnprintf791;
                setOption = candidateSetOption;
                library = candidate;
                published = true;

                return (tuple, list);
            }
            finally
            {
                if (!published)
                    NativeLibrary.Free(candidate);
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint RaiseSystemLimit(nint env)
    {
        try
        {
            NifNativeCallEnvironment.Resolve(env).Failure.Raise(NifNativeArrayNames.SystemLimit);
        }
        catch (Exception failure)
        {
            NifNativeCallbackScope.Fail(failure);
        }

        return 0;
    }
}
