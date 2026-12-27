namespace Erlang;

public sealed class ManagedKernelRegistration : IRuntimeManagedLibrary456
{
    public void Register(ModuleRegistry registry, RuntimeManagedLibraryStage456 stage)
    {
        if (stage == RuntimeManagedLibraryStage456.SeqTrace)
        {
            SeqTraceModule.Register(registry);

            return;
        }
        if (stage is RuntimeManagedLibraryStage456.RawFileIo or RuntimeManagedLibraryStage456.RawFileIoList)
        {
            RawFileIo.Register(registry, stage == RuntimeManagedLibraryStage456.RawFileIoList);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.RamFile)
        {
            ManagedRamFile.Register(registry);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.RawFileIoDelayed)
        {
            RawFileIoDelayed.Register(registry);

            return;
        }
        if (stage is RuntimeManagedLibraryStage456.RawFileIoCompressed
            or RuntimeManagedLibraryStage456.RawFileIoDeflate or RuntimeManagedLibraryStage456.RawFileIoInflate)
        {
            RawFileIoCompressed.Register(
                registry,
                stage switch
                {
                    RuntimeManagedLibraryStage456.RawFileIoDeflate => LocalFileNames.Deflate,
                    RuntimeManagedLibraryStage456.RawFileIoInflate => LocalFileNames.Inflate,
                    _ => LocalFileNames.Compressed
                }
            );

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.FileIoServer)
        {
            FileIoServer.Register(registry);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.Os)
        {
            OsModule.Register(registry);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.KernelRefc)
        {
            KernelRefcModule.Register(registry);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.Rpc)
        {
            Otp.RpcLibrary.Register(registry);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.Erpc)
        {
            ErpcLibrary.Register(registry);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.ErrorLogger)
        {
            ErrorLoggerModule.Register(registry);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.Logger)
        {
            LoggerModule.Register(registry);

            return;
        }
        if (stage == RuntimeManagedLibraryStage456.Application)
        {
            ApplicationModule.Register(registry);

            return;
        }
        if (stage != RuntimeManagedLibraryStage456.File)
        {
            throw new ArgumentOutOfRangeException(nameof(stage));
        }
        FileModule.Register(registry);
    }
}
