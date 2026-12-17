using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamNestedIncludeResolutionChecks
{
    internal const string TestName = "compiler/beam/epp-replaces-only-the-current-directory";

    internal static Task Run()
    {
        DirectoryInfo temporary = Directory.CreateTempSubdirectory("beam-nested-epp-");
        try
        {
            string source = Directory.CreateDirectory(Path.Combine(temporary.FullName, "src")).FullName;
            string first = Directory.CreateDirectory(Path.Combine(temporary.FullName, "first")).FullName;
            string headers = Directory.CreateDirectory(Path.Combine(first, "headers")).FullName;
            string file = Path.Combine(source, "indirect.erl");
            File.WriteAllText(file, "-module(indirect).\n-include(\"headers/nested.hrl\").\n-export([get/0]).\nget() -> ?VALUE.\n");
            File.WriteAllText(Path.Combine(headers, "nested.hrl"), "-include(\"next.hrl\").\n");

            // OTP-29.1.1 compile:file("src/indirect.erl",
            // [binary,deterministic,{i,"first"}]). The value returned by
            // get/0 identifies which of the three distinct headers won.
            File.WriteAllText(Path.Combine(first, "next.hrl"), "-define(VALUE, explicit).\n");
            Verify("102c4cf9134583ee8c09d2ad834485f4d22b84f6599ac593d5902ca56d6eabfc");
            File.WriteAllText(Path.Combine(source, "next.hrl"), "-define(VALUE, main).\n");
            Verify("223a1c2cde92c524750e5061d0dce33d674aad4a69b315dc2b6d18b96bd79598");
            File.WriteAllText(Path.Combine(headers, "next.hrl"), "-define(VALUE, current).\n");
            Verify("2173a1945e134f987164ab28c8505ab237934929437659453d0e69e1304aeee3");

            void Verify(string expected) =>
                BeamOtpImageChecks.Require(CodeGeneration.CompileBeamFile(file, includeDirectories: [first]), expected);
        }
        finally
        {
            temporary.Delete(recursive: true);
        }

        return Task.CompletedTask;
    }
}
