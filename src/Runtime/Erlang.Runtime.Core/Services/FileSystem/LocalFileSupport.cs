namespace Erlang;

internal static class LocalFileSupport
{
    internal static string[] Dependencies(string module) => module switch
    {
        LocalFileNames.Raw => [ErlangModuleNames.Module, LocalFileNames.Module, LocalFileNames.List],
        LocalFileNames.List => [ErlangModuleNames.Module, LocalFileNames.Raw],
        LocalFileNames.Ram => [ErlangModuleNames.Module, FileNameEncodingNames.Module, ListModuleNames.Module],
        LocalFileNames.Delayed => [ErlangModuleNames.Module, GenStatemLibraryNames.Module, LocalFileNames.Buffer, LocalFileNames.Raw],
        LocalFileNames.Compressed => [ErlangModuleNames.Module, GenStatemLibraryNames.Module, ListModuleNames.Module,
            LocalFileNames.Deflate, LocalFileNames.Inflate],
        LocalFileNames.Deflate => [ErlangModuleNames.Module, LocalFileNames.Raw, ZlibNames.Module],
        LocalFileNames.Inflate => [ErlangModuleNames.Module, LocalFileNames.Raw, LocalFileNames.Buffer, ZlibNames.Module],
        LocalFileNames.Server => [ErlangModuleNames.Module, LocalFileNames.Raw, UnicodeNativeNames.Module],
        LocalFileNames.Buffer => [ErlangModuleNames.Module],
        _ => []
    };

    internal static void Validate(RuntimeLibrarySelection selection, RuntimeLibraryStartupOptions options)
    {
        if (!options.StartLocalFileServer)
        {
            if (options.AllowLocalFileWrites)
                throw new InvalidOperationException(LocalFileNames.NeedLocalWrites);

            return;
        }

        bool Selected(string module, bool managed = false) => selection.Modules.Any(item => item.Module == module
            && (!managed || item.Backend == RuntimeModuleBackend.Managed));
        var primFile = selection.Modules.SingleOrDefault(item => item.Module == LocalFileNames.Module);
        if (primFile is not { Backend: RuntimeModuleBackend.Managed }
            || !primFile.Dependencies.Contains(LocalFileNames.Buffer, StringComparer.Ordinal)
            || !primFile.Dependencies.Contains(FileNameEncodingNames.Module, StringComparer.Ordinal)
            || !Selected(LocalFileNames.Buffer, true) || !Selected(LocalFileNames.Server, true)
            || !Selected(LocalFileNames.Raw) || !Selected(LocalFileNames.List) || !Selected(IoModuleNames.Module)
            || !Selected(FileNameEncodingNames.Module))
            throw new InvalidOperationException(LocalFileNames.MissingSupport);
    }

    internal static void Register(RuntimeLibrarySelection selection, ModuleRegistry registry, RuntimeLibraryStartupOptions options)
    {
        foreach (var item in selection.Modules)
        {
            if (item.Backend != RuntimeModuleBackend.Managed) continue;
            switch (item.Module)
            {
                case LocalFileNames.Buffer:
                    ManagedPrimBuffer.Register(registry);
                    break;
                case LocalFileNames.Raw:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.RawFileIo);
                    break;
                case LocalFileNames.List:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.RawFileIoList);
                    break;
                case LocalFileNames.Ram:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.RamFile);
                    break;
                case LocalFileNames.Delayed:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.RawFileIoDelayed);
                    break;
                case LocalFileNames.Compressed:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.RawFileIoCompressed);
                    break;
                case LocalFileNames.Deflate:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.RawFileIoDeflate);
                    break;
                case LocalFileNames.Inflate:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.RawFileIoInflate);
                    break;
                case LocalFileNames.Server:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.FileIoServer);
                    break;
                case LocalFileNames.Module when options.StartLocalFileServer:
                    ManagedPrimFile.Register(registry, options.AllowLocalFileWrites);
                    break;
            }
        }
    }
}
