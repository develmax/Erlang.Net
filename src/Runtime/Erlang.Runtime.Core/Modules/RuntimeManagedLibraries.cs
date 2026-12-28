using System.Reflection;
using System.Runtime.Loader;

namespace Erlang;

internal static class RuntimeManagedLibraries
{
    // The composition project ships this fixed dependency. Resolve it in the
    // runtime's own load context, without directory discovery or backend fallback.
    private static readonly Lazy<IRuntimeManagedLibrary456> Stdlib = new(() =>
    {
        Assembly runtime = typeof(ModuleRegistry).Assembly;
        AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(runtime)!;
        Assembly assembly = context.LoadFromAssemblyName(new AssemblyName(RuntimeManagedLibraryNames.StdlibAssembly));
        Type entry = assembly.GetType(RuntimeManagedLibraryNames.StdlibEntry, throwOnError: true)!;

        return Activator.CreateInstance(entry) as IRuntimeManagedLibrary456
            ?? throw new InvalidOperationException(RuntimeManagedLibraryNames.InvalidEntry);
    });

    private static readonly Lazy<IRuntimeManagedLibrary456> Kernel = new(() =>
    {
        AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(typeof(ModuleRegistry).Assembly)!;
        Assembly assembly = context.LoadFromAssemblyName(new AssemblyName(RuntimeManagedLibraryNames.KernelAssembly));
        Type entry = assembly.GetType(RuntimeManagedLibraryNames.KernelEntry, throwOnError: true)!;

        return Activator.CreateInstance(entry) as IRuntimeManagedLibrary456
            ?? throw new InvalidOperationException(RuntimeManagedLibraryNames.InvalidEntry);
    });

    internal static void Register(ModuleRegistry registry, RuntimeManagedLibraryStage456 stage)
        => (stage is RuntimeManagedLibraryStage456.Rpc or RuntimeManagedLibraryStage456.Erpc
            or RuntimeManagedLibraryStage456.ErrorLogger or RuntimeManagedLibraryStage456.Logger
            or RuntimeManagedLibraryStage456.LocalLogger
            or RuntimeManagedLibraryStage456.File or RuntimeManagedLibraryStage456.Application
            or RuntimeManagedLibraryStage456.RawFileIo or RuntimeManagedLibraryStage456.RawFileIoList
            or RuntimeManagedLibraryStage456.FileIoServer or RuntimeManagedLibraryStage456.RawFileIoDelayed
            or RuntimeManagedLibraryStage456.RawFileIoCompressed or RuntimeManagedLibraryStage456.RawFileIoDeflate
            or RuntimeManagedLibraryStage456.RawFileIoInflate or RuntimeManagedLibraryStage456.RamFile
            or RuntimeManagedLibraryStage456.DiskLogStorage
            or RuntimeManagedLibraryStage456.DiskLogReader or RuntimeManagedLibraryStage456.DiskLogLookup
            or RuntimeManagedLibraryStage456.WrapLogReader
            or RuntimeManagedLibraryStage456.DiskLog or RuntimeManagedLibraryStage456.DiskLogServer
            or RuntimeManagedLibraryStage456.ApplicationEnvironment or RuntimeManagedLibraryStage456.KernelSafe
            or RuntimeManagedLibraryStage456.KernelRefc or RuntimeManagedLibraryStage456.Os
            or RuntimeManagedLibraryStage456.SeqTrace
            ? Kernel.Value : Stdlib.Value).Register(registry, stage);

    internal static void RegisterStdlibFunctions(ProcessRuntime runtime, RuntimeManagedLibraryStage456 stage)
    {
        if (Stdlib.Value is not IRuntimeManagedLocalFunctions handler)
            throw new InvalidOperationException(RuntimeManagedLibraryNames.InvalidEntry);
        handler.RegisterLocalFunctions(runtime, stage);
    }

    internal static void RegisterDirect(ModuleRegistry registry, string module)
        => ((IRuntimeDirectOtp)Stdlib.Value).RegisterDirect(registry, module);

    internal static Assembly StdlibAssembly => Stdlib.Value.GetType().Assembly;
}
