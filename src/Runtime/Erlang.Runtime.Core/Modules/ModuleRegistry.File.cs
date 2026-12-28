namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallManagedFileMetadata(bool allowDirectoryCreation)
        => InstallPreloaded(registry =>
        {
            if (!OperatingSystem.IsWindows())
                PrimFilePosixOperations.Admit();
            foreach (var (name, arity) in PrimFileMetadata.Exports)
                registry.RegisterReviewedManagedLibrary789(
                    PrimFileEncodingNames.ModuleName,
                    name,
                    arity,
                    (context, arguments) => PrimFileMetadata.Read(context, name, arguments)
                );
            foreach (var operation in PrimFileDirectory.Operations(allowDirectoryCreation))
                registry.RegisterReviewedManagedLibrary789(
                    PrimFileEncodingNames.ModuleName,
                    operation,
                    1,
                    (context, arguments) => PrimFileDirectory.Invoke(context, operation, arguments[0])
                );
        });

    internal void InstallManagedFilePrimitive()
        => InstallPreloaded(registry =>
        {
            if (!FileNameEncodingNative.TryCapture(
                FileNameEncodingNames.Module,
                FileNameEncodingNames.Function,
                0,
                out ErlangFunction body
            ))
            {
                throw new InvalidOperationException(LibrarySelectionNames.Primitive);
            }
            registry.RegisterReviewedManagedLibrary789(
                FileNameEncodingNames.Module,
                FileNameEncodingNames.Function,
                0,
                body
            );
        });
}
