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
            Verify("bebf626f8eb160f5d90585a63f260fa704ac9c8a5dfe8706d1d40a72102fab47");
            File.WriteAllText(Path.Combine(source, "next.hrl"), "-define(VALUE, main).\n");
            Verify("1bdcb79598f2284ed44c959a04834afdad739476646198d0b8497bca147a4b1f");
            File.WriteAllText(Path.Combine(headers, "next.hrl"), "-define(VALUE, current).\n");
            Verify("e08828ace2db5f77c57d55da9c83472bc10b94b60cd018266dd8a2271f67ef27");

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
