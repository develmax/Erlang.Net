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
            Verify("b38eef75c106750ef8fa31461c62f577a7bb639a1e66dd638903cc188260e8e1");

            File.WriteAllText(file, "-module(encoding_probe).\n-moduledoc({file,\"docs.md\"}).\n-export([read/0]).\nread() -> ok.\n");
            File.WriteAllText(Path.Combine(imports, "docs.md"), "remote");
            Verify("3b085568e6ea1d3b66b315b36feeb7b1f886a26575091d9d2e329de4353b956f");
            File.WriteAllText(Path.Combine(temporary.FullName, "docs.md"), "local");
            Verify("5c958f79618cda10ac0948d1404a2861ba78246629b61794fa279855c64fe88a");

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
