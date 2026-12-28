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
        DiskLogStorageLibraryNames.Module => DiskLogStorageLibraryNames.Required,
        DiskLogReadLibraryNames.Log => DiskLogReadLibraryNames.ReadDependencies,
        DiskLogReadLibraryNames.Server => DiskLogReadLibraryNames.LookupDependencies,
        DiskLogReadLibraryNames.Reader => DiskLogReadLibraryNames.ReaderDependencies,
        PrimZipNames.Module => [ErlangModuleNames.Module, LocalFileNames.Module, ZlibNames.Module],
        _ => []
    };

    internal static void Validate(RuntimeLibrarySelection selection, RuntimeLibraryStartupOptions options)
    {
        if (selection.Modules.Any(item => item.LocalArchiveLoader)
            && (!options.StartLocalFileServer || !selection.Modules.Any(item => item.LoaderEnvironment)
                || !selection.Modules.Any(item => item.Module == PrimZipNames.Module && item.Backend == RuntimeModuleBackend.Managed)))
            throw new InvalidOperationException(LocalLoaderNames.NeedFiles);
        if (!options.StartLocalFileServer)
        {
            if (options.AllowWorkingDirectoryChanges)
                throw new InvalidOperationException(WorkingDirectoryNames.NeedLocalDirectory);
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
                case DiskLogStorageLibraryNames.Module:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.DiskLogStorage);
                    break;
                case DiskLogReadLibraryNames.Log:
                    RuntimeManagedLibraries.Register(registry, item.DiskLogService
                        ? RuntimeManagedLibraryStage456.DiskLog : RuntimeManagedLibraryStage456.DiskLogReader);
                    break;
                case DiskLogReadLibraryNames.Server:
                    RuntimeManagedLibraries.Register(registry, item.DiskLogService
                        ? RuntimeManagedLibraryStage456.DiskLogServer : RuntimeManagedLibraryStage456.DiskLogLookup);
                    break;
                case DiskLogReadLibraryNames.Reader:
                    RuntimeManagedLibraries.Register(registry, RuntimeManagedLibraryStage456.WrapLogReader);
                    break;
                case PrimZipNames.Module:
                    ManagedPrimZip.Register(registry);
                    break;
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
                    if (options.AllowWorkingDirectoryChanges)
                        VmDirectory.Register(registry, true);
                    else if (selection.Modules.Any(choice => choice.LoaderEnvironment)
                        && selection.Modules.Any(choice => choice.LocalArchiveLoader
                            || choice.Module == LocalLoaderNames.Module && choice.Backend == RuntimeModuleBackend.Beam))
                        VmDirectory.Register(registry, false);
                    break;
            }
        }
    }
}
