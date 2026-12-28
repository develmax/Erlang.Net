using System.Security.Cryptography;

namespace Erlang;

public sealed partial class RuntimeModuleSelection
{
    internal bool BootFiles { get; private init; }
    internal string? BootFile { get; private init; }

    /// <summary>
    /// Select the loader init operations and the initial file handoff to code_server.
    /// Only explicitly named, successfully admitted BEAM images participate.
    /// </summary>
    public static RuntimeModuleSelection ManagedCodeLoaderInit() => new(
        InitializationNames.Module,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module]
    )
    { InitArguments = true, LoaderEnvironment = true, BootFiles = true };

    /// <summary>
    /// Associate an existing local .beam file with this selected BEAM image.
    /// The file is checked during selection and again before startup. The
    /// loader always receives the selection's own bytes. It never executes
    /// replacement contents. The name is available through init:fetch_loaded/0
    /// after startup when ManagedCodeLoaderInit has been selected.
    /// </summary>
    public RuntimeModuleSelection WithBootFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (Backend != RuntimeModuleBackend.Beam || BootFile is not null || !Path.IsPathFullyQualified(path))
            throw new ArgumentException(InitializationNames.BootFile, nameof(path));
        string absolute = Path.GetFullPath(path);
        if (Path.GetFileName(absolute) != Module + LocalLoaderNames.Beam
            || OperatingSystem.IsWindows() && (Path.GetPathRoot(absolute)?.Length != 3 || absolute.AsSpan(2).Contains(':')))
            throw new ArgumentException(InitializationNames.BootFile, nameof(path));
        VerifyBootFile(absolute);

        return new RuntimeModuleSelection(
            Module,
            Backend,
            image,
            Dependencies
        )
        {
            RegistryImports = RegistryImports,
            BootFile = absolute
        };
    }

    internal void VerifyBootFile()
    {
        if (BootFile is { } path)
            VerifyBootFile(path);
    }

    private void VerifyBootFile(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length != image.Length || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new ArgumentException(InitializationNames.BootFile, nameof(path));
        for (var parent = file.Directory; parent != null; parent = parent.Parent)
        {
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new ArgumentException(InitializationNames.BootFile, nameof(path));
        }

        using var stream = file.OpenRead();
        if (!SHA256.HashData(stream).AsSpan().SequenceEqual(SHA256.HashData(image)))
            throw new ArgumentException(InitializationNames.BootFile, nameof(path));
    }
}
