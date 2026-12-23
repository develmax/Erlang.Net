using System.IO.Compression;

namespace Erlang.Compiler;

internal sealed class BeamIncludeResolver(
    string? otpLibraryDirectory,
    IReadOnlyList<string> includeDirectories,
    IReadOnlyDictionary<int, string>? recordedIncludeSearchDirectories = null,
    BeamIncludePathMap? pathMap = null,
    string? mainPhysicalPath = null,
    bool useEnvironment = false
)
{
    private const string LibraryPathVariable = "ERL_LIBS";
    private const string ArchiveExtension = ".ez";
    private const string Ebin = "ebin";
    private readonly string[] libraryRoots = LibraryRoots(otpLibraryDirectory, useEnvironment);
    private readonly bool allowUnbuiltSource = otpLibraryDirectory is not null
        && !otpLibraryDirectory.Contains(Path.PathSeparator);

    private static string[] LibraryRoots(string? supplied, bool useEnvironment)
    {
        string? paths = supplied ?? (useEnvironment ? Environment.GetEnvironmentVariable(LibraryPathVariable) : null);
        if (string.IsNullOrEmpty(paths))
            return [];

        return paths.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Directory.Exists)
            .Select(Path.GetFullPath)
            .ToArray();
    }

    // When supplied, includes come exclusively from the editor snapshot.
    internal Func<string, string, bool, (string Path, string Text)?>? Snapshot { get; init; }

    internal ErlangDebugMap? DebugMap { get; set; }

    internal string? SourceArgument => pathMap?.SourceArgument;

    internal Action<string, ReadOnlyMemory<byte>>? VerifyInput { get; init; }

    internal BeamResolvedInclude? ResolveInclude(
        string sourceArgument,
        string currentPath,
        string? currentArgument,
        string requested,
        bool library
    )
    {
        if (!IsRelativeInclude(requested))
        {
            return null;
        }

        string input = mainPhysicalPath ?? currentPath;
        var main = new BeamIncludeSearchDirectory(
            pathMap?.PhysicalSourceDirectory ?? Path.GetDirectoryName(input)!,
            RecordedDirectory(sourceArgument)
        );
        var current = currentPath == input
            ? main
            : new BeamIncludeSearchDirectory(
                Path.GetDirectoryName(currentPath)!,
                RecordedDirectory(currentArgument ?? ".")
            );

        // compile:parse_module supplies [".", Dir | inc_paths(Opts)].
        // epp:enter_file2 replaces only the head it prepended. Thus the
        // main directory is still searched while inside another header.
        var working = pathMap?.WorkingDirectory ?? new BeamIncludeSearchDirectory(Directory.GetCurrentDirectory(), ".");
        var candidate = ResolveCandidate(current, requested)
            ?? ResolveCandidate(working, requested)
            ?? ResolveCandidate(main, requested);
        if (candidate is not null)
        {
            return candidate;
        }

        foreach (var directory in SearchPath())
        {
            candidate = ResolveCandidate(directory, requested);
            if (candidate is not null)
            {
                return candidate;
            }
        }

        if (!library)
        {
            return null;
        }

        if (pathMap is null)
        {
            return ResolveLibrary(requested) is { } header ? new(header) : null;
        }

        string[] parts = requested.Split('/', 2);
        if (parts.Length == 2 && IsRelativeInclude(parts[1])
            && pathMap.Libraries.TryGetValue(parts[0], out var application))
        {
            return ResolveCandidate(application, parts[1]);
        }

        return null;
    }

    private IEnumerable<BeamIncludeSearchDirectory> SearchPath()
    {
        if (pathMap is not null)
        {
            return pathMap.IncludeDirectories;
        }

        return includeDirectories.Select((path, index) =>
            new BeamIncludeSearchDirectory(path, recordedIncludeSearchDirectories?.GetValueOrDefault(index) ?? "."));
    }

    // epp:scan_filedoc_content/4 passes exactly the head of its
    // search path to file:path_open/3. There is no include fallback.
    internal BeamResolvedInclude? ResolveBesideSource(
        string currentPath,
        string currentArgument,
        string requested
    )
    {
        if (!IsRelativeInclude(requested))
        {
            return null;
        }

        string recorded = RecordedDirectory(currentArgument);
        bool main = currentPath == mainPhysicalPath;
        string? physical = main ? pathMap?.PhysicalSourceDirectory : null;
        // With a bare source argument the head of the EPP path is ".".
        // A relocated build maps that directory to the source tree, even
        // when the .erl itself was read from the installed release.
        if (main && physical is null && recorded == "." && pathMap is not null)
        {
            return ResolveCandidate(pathMap.WorkingDirectory, requested);
        }

        var directory = new BeamIncludeSearchDirectory(physical ?? Path.GetDirectoryName(currentPath)!, recorded);

        return ResolveCandidate(directory, requested);
    }

    private static bool IsRelativeInclude(string requested) =>
        !string.IsNullOrWhiteSpace(requested) && requested.IndexOf('\0') < 0 && !Path.IsPathRooted(requested);

    private BeamResolvedInclude? ResolveCandidate(BeamIncludeSearchDirectory directory, string requested)
    {
        string? physicalPath = pathMap?.SourceRelocation?.Resolve(directory.PhysicalDirectory, requested)
            ?? Path.GetFullPath(requested, directory.PhysicalDirectory);
        if (!File.Exists(physicalPath))
        {
            physicalPath = ResolveRenamedChild(directory, requested);
            if (physicalPath is null)
            {
                return null;
            }
        }

        string recordedPath = directory.RecordedDirectory == "."
            ? requested
            : JoinRecordedPath(directory.RecordedDirectory, requested);

        return new(physicalPath, recordedPath);
    }

    private static string? ResolveRenamedChild(BeamIncludeSearchDirectory directory, string requested)
    {
        if (directory.PhysicalChildDirectories is not { } children)
        {
            return null;
        }

        string relative = JoinRecordedPath(".", requested);
        int separator = relative.IndexOf('/');
        if (separator <= 0 || !children.TryGetValue(relative[..separator], out string? child))
        {
            return null;
        }

        string path = Path.GetFullPath(relative[(separator + 1)..], child);

        return File.Exists(path) ? path : null;
    }

    private static string RecordedDirectory(string recordedPath)
    {
        int separator = recordedPath.LastIndexOf('/');

        return separator switch
        {
            -1 => ".",
            0 => "/",
            _ => recordedPath[..separator]
        };
    }

    private static string JoinRecordedPath(string directory, string requested)
    {
        string path = directory.TrimEnd('/') + "/" + requested;
        string joined = string.Join('/', path.Split('/').Where(part => part.Length > 0 && part != "."));

        return path.StartsWith('/') ? "/" + joined : joined;
    }

    internal string? ResolveLibrary(string requested)
    {
        if (!IsRelativeInclude(requested))
        {
            return null;
        }

        if (libraryRoots.Length == 0)
        {
            return null;
        }

        string[] parts = requested.Split('/', 2);
        if (parts.Length != 2 || parts[0].Length == 0 || !parts[0].All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            return null;
        }
        string? application = FindApplication(parts[0]);
        if (application is null)
        {
            return null;
        }
        string header = Path.GetFullPath(parts[1], application);
        string relative = Path.GetRelativePath(application, header);

        return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || !File.Exists(header)
            ? null
            : header;
    }

    private string? FindApplication(string application)
    {
        // ERL_LIBS order takes precedence over versions in later roots.
        foreach (string root in libraryRoots)
        {
            try
            {
                string? directory = SelectApplication(root, application);
                if (directory is not null)
                    return directory;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The code server skips roots it cannot list.
            }
        }

        return null;
    }

    // OTP code_server chooses a bundle for each name before checking ebin.
    // The first path for the application (the prefix before '-') owns all its
    // headers, even when the requested file exists only in an older version.
    private string? SelectApplication(string root, string application)
    {
        var winners = new Dictionary<string, Bundle>(StringComparer.Ordinal);
        int count = 0;
        foreach (string path in Directory.EnumerateFileSystemEntries(root, application + "*"))
        {
            string name = Path.GetFileName(path);
            if (name != application && name != application + ArchiveExtension && !name.StartsWith(application + "-", StringComparison.Ordinal))
                continue;
            count++;
            Bundle candidate = Bundle.Parse(name);
            if (!winners.TryGetValue(candidate.Name, out var best) || candidate.Precedes(best))
                winners[candidate.Name] = candidate;
        }

        foreach (var bundle in winners.Values.OrderByDescending(item => item.Name, StringComparer.Ordinal))
        {
            string name = bundle.DirectoryName;
            bool archive = name.EndsWith(ArchiveExtension, StringComparison.Ordinal);
            string basename = archive ? name[..^ArchiveExtension.Length] : name;
            string directory = Path.Combine(root, basename);
            // Preserve the single explicit source tree API without admitting
            // unbuilt trees into the installed application search path.
            if (!archive && (allowUnbuiltSource && count == 1 && Directory.Exists(directory)
                || Directory.Exists(Path.Combine(directory, Ebin))))
                return directory;

            // code:lib_dir/1 removes the archive extension. EPP opens the
            // header on disk beside the archive, never from its ZIP contents.
            if (HasArchiveCode(directory + ArchiveExtension, basename))
                return directory;
        }

        return null;
    }

    private static bool HasArchiveCode(string path, string basename)
    {
        if (!File.Exists(path))
            return false;

        string[] parts = basename.Split('-', StringSplitOptions.RemoveEmptyEntries);
        string shortName = parts.Length > 1 ? string.Join('-', parts[..^1]) : basename;
        string fullPrefix = basename + "/" + Ebin + "/";
        string shortPrefix = shortName + "/" + Ebin + "/";
        try
        {
            using var archive = ZipFile.OpenRead(path);

            return archive.Entries.Any(entry =>
                entry.FullName.StartsWith(fullPrefix, StringComparison.Ordinal)
                || entry.FullName.StartsWith(shortPrefix, StringComparison.Ordinal));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed record Bundle(string Name, string[] Version, string DirectoryName)
    {
        internal static Bundle Parse(string directory)
        {
            string basename = directory.EndsWith(ArchiveExtension, StringComparison.Ordinal) ? directory[..^ArchiveExtension.Length] : directory;
            string[] parts = basename.Split('-', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 1)
            {
                string[] version = parts[^1].Split('.', StringSplitOptions.RemoveEmptyEntries);
                if (version.All(component => component.All(char.IsAsciiDigit)))
                    return new Bundle(string.Join('-', parts[..^1]), version, directory);
            }

            return new Bundle(directory, ["0"], directory);
        }

        internal bool Precedes(Bundle other)
        {
            // Compare arbitrary-size decimal integers without narrowing to CLR version fields.
            for (int i = 0; i < Math.Min(Version.Length, other.Version.Length); i++)
            {
                var left = Version[i].AsSpan().TrimStart('0');
                var right = other.Version[i].AsSpan().TrimStart('0');
                if (left.Length != right.Length)
                    return left.Length > right.Length;
                int order = left.SequenceCompareTo(right);
                if (order != 0)
                    return order > 0;
            }
            if (Version.Length != other.Version.Length)
                return Version.Length > other.Version.Length;

            bool archive = DirectoryName.EndsWith(ArchiveExtension, StringComparison.Ordinal);
            if (archive != other.DirectoryName.EndsWith(ArchiveExtension, StringComparison.Ordinal))
                return !archive;

            return string.CompareOrdinal(DirectoryName, other.DirectoryName) > 0;
        }
    }
}
