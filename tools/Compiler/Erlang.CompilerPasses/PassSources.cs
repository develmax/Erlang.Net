using System.Security.Cryptography;
using Erlang;
using Erlang.Compiler;
using Erlang.Compiler.Passes;

internal static class PassSources
{
    private static string CompilerVersion => OtpBuildRules.Compiler(true);
    // The constant is an input to the build of the compiler itself. Keep
    // the macro distinct from identical string literals in upstream code.
    internal const string CompilerVersionParameter = "$otp_compiler_build_version";
    private const string Manifest = "inputs.sha256";
    private const string AsnManifest = "asn1.sha256";
    private const string BootstrapOptions = "bootstrap.defines";

    internal static IEnumerable<string> Notices(string path)
    {
        // Keep the complete license blocks, including the two notices in yecc output.
        bool inNotice = false;
        bool leading = true;
        foreach (string line in File.ReadLines(path))
        {
            if (!line.StartsWith('%'))
            {
                leading = false;
            }

            if (line.Contains("%CopyrightBegin%", StringComparison.Ordinal))
            {
                inNotice = true;
            }

            if (inNotice || leading)
            {
                yield return "// " + line.TrimStart('%').TrimStart();
            }

            if (line.Contains("%CopyrightEnd%", StringComparison.Ordinal))
            {
                inNotice = false;
                leading = false;
            }
        }
    }

    private static string Digest(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> utf8 = bytes.StartsWith(System.Text.Encoding.UTF8.Preamble)
            ? bytes[System.Text.Encoding.UTF8.Preamble.Length..]
            : bytes;
        string text = System.Text.Encoding.UTF8.GetString(utf8).ReplaceLineEndings("\n");

        return Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    internal static IReadOnlyList<(ModuleDefinition Module, string Path, string[] Notices)> Read(string root, bool asn1)
    {
        var inputs = File.ReadLines(Path.Combine(AppContext.BaseDirectory, asn1 ? AsnManifest : Manifest))
            .Select(row => row.Split("  ", StringSplitOptions.None))
            .ToDictionary(parts => parts[1], parts => parts[0], StringComparer.Ordinal);
        var defines = (asn1 ? Enumerable.Empty<string>() : File.ReadLines(Path.Combine(AppContext.BaseDirectory, BootstrapOptions)))
            .Select(row => row.Split('\t'))
            .ToLookup(parts => parts[0], parts => parts[1], StringComparer.Ordinal);

        // An unexpected file next to a source can shadow a pinned -I
        // input. Check the path and the bytes that EPP actually opened.
        void VerifyInput(string file, ReadOnlyMemory<byte> contents)
        {
            string request = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!inputs.TryGetValue(request, out string? expected) || Digest(contents.Span) != expected)
            {
                throw new InvalidDataException(PassGenerationDiagnostics.Input(request));
            }
        }

        // Resolve headers in the same order as the pinned compiler and syntax_tools builds.
        string library = Path.Combine(root, "source/lib");
        string[] includes = [Path.Combine(library, "stdlib/include"), Path.Combine(library, "syntax_tools/include"), Path.Combine(root, "generated-inputs")];
        var result = new List<(ModuleDefinition, string, string[])>();
        foreach ((string relative, string digest) in inputs)
        {
            string path = Path.GetFullPath(relative, root);
            if (Digest(File.ReadAllBytes(path)) != digest)
            {
                throw new InvalidDataException(PassGenerationDiagnostics.Input(relative));
            }

            if (Path.GetExtension(path) != ".erl")
            {
                continue;
            }

            var macros = new Dictionary<string, Term> { ["COMPILER_VSN"] = Term.A(CompilerVersionParameter) };
            foreach (string definition in defines[relative])
            {
                macros.Add(definition, Term.A("true"));
            }

            var profile = new BeamReleaseBuildProfile(
                CompilerVersion,
                path,
                Path.GetDirectoryName(path)!,
                [],
                [],
                PreprocessorDefinitions: macros
            );
            if (asn1)
            {
                string app = relative.Split('/') is ["source", "lib", var owner, ..] ? owner : string.Empty;
                profile = OtpMakeTargets.Resolve(app, Path.GetFileNameWithoutExtension(path), profile)!;
            }

            var resolver = new BeamIncludeResolver(library, includes, mainPhysicalPath: path)
            {
                VerifyInput = VerifyInput
            };
            var module = BeamPassCompiler.ReadManagedModule(path, resolver, profile);
            result.Add((module, relative, Notices(path).ToArray()));
        }

        if (result.Count == 0 || defines.Any(group => !inputs.ContainsKey(group.Key)))
        {
            throw new InvalidDataException(PassGenerationDiagnostics.IncompleteManifest);
        }

        return result;
    }
}
