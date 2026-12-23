using Erlang.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

internal static class ManagedCorpus
{
    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path)).ToArray();

    internal static BeamCorpusResult Build(
        string target,
        string relative,
        string source,
        string library,
        BeamReleaseBuildProfile? profile,
        string report
    )
    {
        string stage = "GenerationFailed";
        try
        {
            string code = CodeGeneration.CompileModuleFile(source, library, buildProfile: profile);
            bool package = Environment.GetEnvironmentVariable("ERLANG_CORPUS_OTP_PACKAGES") == "1";
            if (package)
            {
                string portable = relative.Replace('\\', '/');
                code = code.Replace(source.Replace("\\", "\\\\"), portable, StringComparison.Ordinal)
                    .Replace(source, portable, StringComparison.Ordinal);
            }
            string path = Path.Combine(report + ".sources", Path.ChangeExtension(target, ".g.cs"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, code);
            stage = "RoslynFailed";
            var tree = CSharpSyntaxTree.ParseText(
                code,
                path: package ? Path.ChangeExtension(target, ".g.cs").Replace('\\', '/') : path,
                encoding: System.Text.Encoding.UTF8
            );
            var compilation = CSharpCompilation.Create(
                (package ? "Erlang.Otp.Generated." : "") + Path.GetFileNameWithoutExtension(source),
                [tree],
                References,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                    deterministic: package, concurrentBuild: false)
            );
            using var image = new MemoryStream();
            using var symbols = package ? new MemoryStream() : null;
            var result = compilation.Emit(
                image,
                pdbStream: symbols,
                options: package ? new EmitOptions(
                    debugInformationFormat: DebugInformationFormat.PortablePdb,
                    pdbFilePath: compilation.AssemblyName + ".pdb"
                ) : null
            );
            if (result.Success)
            {
                string assembly = Path.Combine(report + ".assemblies", Path.ChangeExtension(target, ".dll"));
                Directory.CreateDirectory(Path.GetDirectoryName(assembly)!);
                using var file = new FileStream(assembly, FileMode.CreateNew);
                image.WriteTo(file);
                if (symbols != null)
                {
                    using var pdb = new FileStream(Path.ChangeExtension(assembly, ".pdb"), FileMode.CreateNew);
                    symbols.WriteTo(pdb);
                }
            }

            return result.Success
                ? new(target, "Built", relative)
                : new(
                    target,
                    stage,
                    relative,
                    string.Join("\n", result.Diagnostics
                    .Where(d => d.Severity == DiagnosticSeverity.Error).Take(ManagedCorpusLimits.MaximumReportedErrors))
                );
        }
        catch (Exception error)
        {
            return new(
                target,
                stage,
                relative,
                error.ToString()
            );
        }
    }
}
