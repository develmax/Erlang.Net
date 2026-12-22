using System.Text;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamEppSourceFileChecks
{
    internal const string TestName = "compiler/beam/epp-source-encoding-and-filedoc-path";
    private const string Unexpected = "Incorrect source diagnostic or position for ";
    private const string FileName = "encoding_probe.erl";

    internal static Task Run()
    {
        var temporary = Directory.CreateTempSubdirectory("beam-source-io-");
        try
        {
            string file = Path.Combine(temporary.FullName, FileName);
            string imports = Directory.CreateDirectory(Path.Combine(temporary.FullName, "other")).FullName;
            byte[] invalid = Encoding.Latin1.GetBytes("-module(encoding_probe).\n-export([read/0]).\nread() -> \"ÿ\".\n");
            File.WriteAllBytes(file, invalid);
            RejectFile("{{3,11},file_io_server,invalid_unicode}");
            File.WriteAllBytes(file, [0x80, .. invalid]);
            RejectFile("{{1,1},epp,cannot_parse}");
            File.WriteAllBytes(file, [.. "% coding: latin-1\n"u8, .. invalid]);
            Verify("243934d30bb8763e74b9337c6ecc678ea79c9e43b366ede136019571446719ce");

            File.WriteAllText(file, "-module(encoding_probe).\n-moduledoc({file,\"docs.md\"}).\n-export([read/0]).\nread() -> ok.\n");
            File.WriteAllText(Path.Combine(imports, "docs.md"), "remote");
            Verify("7a6f2bcb3392194e5b47fa16715e9e2c4b7d67505131c8ce0d46e86ad3d432ec");
            File.WriteAllText(Path.Combine(temporary.FullName, "docs.md"), "local");
            Verify("49b29d1882f99ea38e5af96f829d560c35f96a02b7f878aa4d6460738b2e0e30");

            byte[] Compile() => CodeGeneration.CompileBeamFile(file, includeDirectories: [imports]);

            void Verify(string expected) => BeamOtpImageChecks.Require(Compile(), expected);

            void RejectFile(string detail)
            {
                try
                {
                    _ = Compile();
                }
                catch (CompileException error) when (error.Code == CompilerDiagnosticCodes.Syntax
                    && error.Message.Contains(detail, StringComparison.Ordinal))
                {
                    return;
                }

                throw new InvalidOperationException(Unexpected + detail);
            }

            const string source = "-module(encoding_probe).\r\n-export([read/0]).\r\nread() -> {\"😃\", Unknown}.\r\n";
            try
            {
                _ = CodeGeneration.CompileBeamModule(source, FileName);
            }
            catch (CompileException error) when (error.Code == CompilerDiagnosticCodes.Syntax
                && error.Offset == source.IndexOf("Unknown", StringComparison.Ordinal))
            {
                return Task.CompletedTask;
            }

            throw new InvalidOperationException(Unexpected + source);
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }
}
