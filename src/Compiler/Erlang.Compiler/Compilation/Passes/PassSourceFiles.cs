using System.Text;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler.Passes;

/// <summary>Read-only file and I/O devices used by the translated epp server.
/// Source arguments and CWD belong to the build. Physical paths belong to the host.
/// Only the supplied source, include resolver and library roots are available.</summary>
internal sealed class PassSourceFiles(
    string path,
    string? source,
    BeamIncludeResolver? resolver,
    BeamReleaseBuildProfile profile
)
{
    private const int FileInfoTupleSize = 14;
    private readonly Stack<Input> open = new();
    private Input? primary;

    internal int Offset(object location) => primary?.Offset(location) ?? 0;

    private readonly Dictionary<string, string> roots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> executablePaths = new(StringComparer.Ordinal);

    internal Dictionary<string, string> DebugFiles { get; } = new(StringComparer.Ordinal);

    internal string Argument => resolver?.SourceArgument ?? BeamReleaseMetadataWriter.SourceName(profile);

    internal IReadOnlyDictionary<string, string> ExecutablePaths => executablePaths;

    internal object LibraryDirectory(string library)
    {
        if (resolver is null || !library.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            return new object[] { "error", "bad_name" };
        }

        string directory = profile.IncludePathMap?.Libraries.GetValueOrDefault(library)?.RecordedDirectory
            ?? profile.RecordedIncludeLibraryRoots?.GetValueOrDefault(library)
            ?? library;
        roots[directory.TrimEnd('/') + "/"] = library;

        return Text(directory);
    }

    private byte[] ReadInput(string physical)
    {
        byte[] contents = File.ReadAllBytes(physical);
        resolver?.VerifyInput?.Invoke(physical, contents);

        return contents;
    }

    internal object FileOperation(string function, object[] arguments)
    {
        object first = arguments[0];
        switch (function)
        {
            case "open" when open.Count == 0 && Chars(first) == Argument:
                var main = new Input(
                    path,
                    Argument,
                    source is null ? ReadInput(path) : Encoding.UTF8.GetBytes(source),
                    false
                );
                primary = main;
                open.Push(main);

                return new object[] { "ok", main };
            case "path_open":
                return OpenInclude(
                    Chars(arguments[1]),
                    false,
                    arguments[2],
                    first is Link directories && directories.Tail == Empty
                );
            case "open":
                string name = Chars(first);
                foreach (var (root, library) in roots)
                {
                    if (name.StartsWith(root, StringComparison.Ordinal))
                    {
                        return OpenInclude(library + "/" + name[root.Length..], true, arguments[1]);
                    }
                }

                return new object[] { "error", "enoent" };
            case "close" when first == open.Peek():
                open.Pop();

                return "ok";
            case "position" when first is Input positioned:
                return positioned.Position(arguments[1]);
            case "read" when first is Input input:
                return input.Read(Int(arguments[1]));
            case "read_file_info" when first is Input file:
                object[] info = Enumerable.Repeat<object>("undefined", FileInfoTupleSize).ToArray();
                info[0] = "file_info";
                info[1] = file.Length;

                return new object[] { "ok", info };
            default:
                throw Failure(ErlangErrorReasons.BadArgument);
        }
    }

    private object OpenInclude(
        string request,
        bool library,
        object modes,
        bool localOnly = false
    )
    {
        Input parent = open.Peek();
        var buffer = resolver?.Snapshot?.Invoke(parent.Physical, request, library);
        if (resolver?.Snapshot != null && buffer == null)
        {
            return new object[] { "error", "enoent" };
        }
        BeamResolvedInclude? resolved = buffer is { } file ? new BeamResolvedInclude(file.Path, file.Path) : localOnly
            ? resolver?.ResolveBesideSource(parent.Physical, parent.Argument, request)
            : resolver?.ResolveInclude(
                Argument,
                parent.Physical,
                parent.Argument,
                request,
                library
            );
        if (resolved is null)
        {
            return new object[] { "error", "enoent" };
        }

        string basename = Path.GetFileName(resolved.PhysicalPath);
        // The caller may stage the library tree beside the source. Preserve
        // the first search hit, and project a library name only when this is
        // the very same file that the selected library root resolves.
        string? libraryRequest = library ? request : null;
        if (!library && profile.IncludePathMap is null && profile.RecordedIncludeLibraryRoots is not null
            && request.Contains('/') && resolver!.ResolveLibrary(request) == resolved.PhysicalPath)
        {
            libraryRequest = request;
        }

        string recorded = (profile.IncludePathMap is null ? null : resolved.RecordedPath)
            ?? BeamReleaseMetadataWriter.RecordedIncludeFile(profile, basename, libraryRequest)
            ?? resolved.RecordedPath
            ?? request;
        string? executable = profile.RecordedExecutableIncludePaths?.GetValueOrDefault(request)
            ?? profile.RecordedExecutableIncludePaths?.GetValueOrDefault(basename);
        if (executable is not null && executable != recorded)
        {
            executablePaths[recorded] = executable;
        }

        if (resolver?.DebugMap != null)
            DebugFiles[recorded] = Path.GetFullPath(resolved.PhysicalPath);
        var child = new Input(
            resolved.PhysicalPath,
            recorded,
            buffer is { } data ? Encoding.UTF8.GetBytes(data.Text) : ReadInput(resolved.PhysicalPath),
            Each(modes).Contains("binary")
        );
        open.Push(child);

        return library ? new object[] { "ok", child } : new object[] { "ok", child, Text(recorded) };
    }

    internal sealed class Input(
        string physical,
        string argument,
        byte[] bytes,
        bool binary
    )
    {
        private int offset;
        private string encoding = "latin1";
        private static readonly UTF8Encoding StrictUtf8 = new(false, true);
        private object? characters;
        private string? decoded;
        private bool invalidUnicode;

        // OTP reports one-based line and Unicode column. The host diagnostic
        // offset indexes the original UTF-16 buffer, including CR in CRLF.
        internal int Offset(object location)
        {
            if (decoded is null)
            {
                return 0;
            }

            int line;
            int column;
            switch (location)
            {
                case object[] { Length: 2 } pair:
                    line = Int(pair[0]);
                    column = Int(pair[1]);
                    break;
                case long value:
                    line = Int(value);
                    column = 1;
                    break;
                default:
                    return 0;
            }

            int index = 0;
            while (line > 1)
            {
                int next = decoded.IndexOf('\n', index);
                if (next < 0)
                {
                    return decoded.Length;
                }

                index = next + 1;
                line--;
            }

            while (column > 1 && index < decoded.Length && decoded[index] != '\n')
            {
                index += Rune.GetRuneAt(decoded, index).Utf16SequenceLength;
                column--;
            }

            return index;
        }

        internal static Input FromText(string source, string path) =>
            new(
                path,
                path,
                Encoding.UTF8.GetBytes(source),
                false
            )
            { encoding = "utf8" };

        internal string Physical => physical;

        internal string Argument => argument;

        internal long Length => bytes.LongLength;

        internal object Position(object location)
        {
            if (location is not "cur")
            {
                offset = Int(location);
                characters = null;
            }

            return new object[] { "ok", (long)offset };
        }

        internal object Read(int count)
        {
            if (offset >= Length && count > 0)
            {
                return "eof";
            }

            int length = Math.Min(count, bytes.Length - offset);
            var range = bytes.AsSpan(offset, length);
            offset += length;
            object contents = binary ? new BitString(range) : Text(Encoding.Latin1.GetString(range));

            return new object[] { "ok", contents };
        }

        internal object Io(string function, object[] arguments)
        {
            switch (function)
            {
                case "getopts":
                    return From([new object[] { "binary", Bool(binary) }, new object[] { "encoding", encoding }]);
                case "setopts":
                    foreach (object option in Each(arguments[1]))
                    {
                        switch (option)
                        {
                            case "binary":
                                binary = true;
                                break;
                            case object[] { Length: 2 } pair when pair[0] is "binary":
                                binary = Truth(pair[1]);
                                break;
                            case object[] { Length: 2 } pair when pair[0] is "encoding":
                                encoding = (string)pair[1];
                                break;
                        }
                    }

                    return "ok";
                case "scan_erl_form":
                    return Scan(arguments[2], arguments[3]);
                default:
                    throw Failure(ErlangErrorReasons.BadArgument);
            }
        }

        internal object Scan(object location, object options)
        {
            if (characters is null)
            {
                Encoding decoder = encoding == "latin1" ? Encoding.Latin1 : StrictUtf8;
                ReadOnlySpan<byte> buffer = bytes.AsSpan(offset);
                invalidUnicode = false;
                try
                {
                    decoded = decoder.GetString(buffer);
                }
                catch (DecoderFallbackException error)
                {
                    // io_lib:get_until supplies complete characters before
                    // the failed read. Do not substitute U+FFFD in a literal.
                    decoded = decoder.GetString(buffer[..error.Index]);
                    invalidUnicode = true;
                }

                characters = ListOn(
                    invalidUnicode ? Empty : "eof",
                    decoded.EnumerateRunes().Select(rune => (object)(long)rune.Value).ToArray()
                );
            }

            if (characters == Empty && invalidUnicode)
            {
                return new object[] { "error", "tokens" };
            }

            object result = Pass_erl_scan.Run_tokens_4(
                Empty,
                characters,
                location,
                options
            );
            // file_io_server:invalid_unicode_error/4 reports the location
            // from erl_scan:continuation_location/1, then closes the device.
            if (invalidUnicode && result is object[] { Length: 2 } more && more[0] is "more"
                && more[1] is object[] continuation && continuation[0] is "erl_scan_continuation")
            {
                object position = continuation[2] is "no_col"
                    ? continuation[4]
                    : new object[] { continuation[4], continuation[2] };
                characters = Empty;

                return new object[] { "error", new object[] { position, "file_io_server", "invalid_unicode" }, position };
            }

            if (result is not object[] { Length: 3 } done || done[0] is not "done")
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }

            characters = done[2];

            return done[1];
        }
    }
}
