using System.Security.Cryptography;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamReleaseInputChecks
{
    internal const string TestName = "compiler/beam/release-targets-follow-schemas-and-assembly-inputs";
    private const string WrongRule = "Release input discovery selected an unrelated build rule.";
    private const string ErlangSource = "-module(renamed).\n";
    private const string Module = "WireExample";
    private const string Schema = """
        WireExample DEFINITIONS IMPLICIT TAGS ::= BEGIN
        Envelope ::= SEQUENCE { counter INTEGER, label OCTET STRING OPTIONAL }
        END
        """;

    internal static Task Run()
    {
        var temporary = Directory.CreateTempSubdirectory("otp-inputs-");
        try
        {
            CheckErlangInputs(temporary.FullName);
            CheckMakeTargets();
            CheckSchema(temporary.FullName);
        }
        finally
        {
            temporary.Delete(recursive: true);
        }

        return Task.CompletedTask;
    }

    private static void CheckErlangInputs(string root)
    {
        const string preloaded = "erts-17.1";
        const string certificates = OtpWindowsPublicKeyIncludePaths.Application;
        foreach (string application in new[] { preloaded, certificates })
        {
            string app = Path.Combine(root, "lib", application);
            string folder = Directory.CreateDirectory(Path.Combine(app, "src")).FullName;
            string source = Path.Combine(folder, "renamed.erl");
            File.WriteAllText(source, ErlangSource);

            BeamReleaseBuildProfile Find() =>
                OtpWindowsReleaseProfiles.FindForSource(application, Path.GetRelativePath(root, source), source)
                    ?? throw new InvalidOperationException(WrongRule);

            var ordinary = Find();
            if (application == preloaded)
            {
                File.WriteAllText(Path.ChangeExtension(source, ".S"), "{module,renamed}.\n");
                var assembly = Find();
                if (!ordinary.SourcePath.EndsWith("/renamed.erl", StringComparison.Ordinal)
                    || !assembly.SourcePath.EndsWith("/renamed.S", StringComparison.Ordinal)
                    || assembly.CompilerVersion == ordinary.CompilerVersion)
                {
                    throw new InvalidOperationException(WrongRule);
                }
            }
            else
            {
                string schemas = Directory.CreateDirectory(Path.Combine(app, "asn1")).FullName;
                File.WriteAllText(Path.Combine(schemas, "renamed.set.asn"), "First.asn1\nSecond.asn1\n");
                var generated = Find();
                if (!ordinary.WorkingDirectory.EndsWith("/src", StringComparison.Ordinal)
                    || !generated.WorkingDirectory.EndsWith("/asn1", StringComparison.Ordinal)
                    || generated.RecordedSourceFile != "../src/renamed.erl")
                {
                    throw new InvalidOperationException(WrongRule);
                }
            }
        }
    }

    private static void CheckMakeTargets()
    {
        static BeamReleaseBuildProfile Find(string app, string path) =>
            OtpWindowsReleaseProfiles.FindForSource(app, "lib/" + app + "/" + path)
                ?? throw new InvalidOperationException(WrongRule);

        const string application = "inets-9.8";
        var server = Find(application, "src/http_server/renamed.erl");
        var client = Find(application, "src/http_client/renamed.erl");
        var unrelated = Find(application, "src/http_client/httpd_acceptor_sup.erl");
        if (server.PreprocessorDefinitions?.ContainsKey("SERVER_SOFTWARE") != true
            || client.PreprocessorDefinitions?.ContainsKey("SERVER_SOFTWARE") == true
            || unrelated.WorkingDirectory != client.WorkingDirectory
            || !unrelated.IncludeDirectories.SequenceEqual(client.IncludeDirectories)
            || OtpWindowsReleaseProfiles.FindForSource(application, "renamed.erl") is not null
            || OtpWindowsReleaseProfiles.FindForSource(application, "lib/wx-2.7/src/renamed.erl") is not null)
        {
            throw new InvalidOperationException(WrongRule);
        }

        var excluded = new HashSet<string>(StringComparer.Ordinal) { "ebin/renamed.beam", "generated" };
        if (!OtpWindowsPrebuild.Matches(excluded, "ebin/renamed.beam")
            || !OtpWindowsPrebuild.Matches(excluded, "generated/input.erl")
            || OtpWindowsPrebuild.Matches(excluded, "ebin/renamed.beam.old")
            || OtpWindowsPrebuild.Matches(excluded, "generated_extra/input.erl"))
        {
            throw new InvalidOperationException(WrongRule);
        }

        const string wx = "wx-2.7";
        var rebuilt = Find(wx, "src/gen/gl.erl");
        var generated = Find(wx, "src/gen/glu.erl");
        var renamed = Find(wx, "src/gen/renamed.erl");
        if (rebuilt.CompilerVersion == generated.CompilerVersion
            || renamed.CompilerVersion != generated.CompilerVersion
            || renamed.WorkingDirectory != generated.WorkingDirectory
            || renamed.RecordedSourceFile != "gen/renamed.erl"
            || renamed.PreprocessorDefinitions?.ContainsKey("CAN_BUILD_DRIVER") != true)
        {
            throw new InvalidOperationException(WrongRule);
        }
    }

    private static void CheckOutput(string root)
    {
        // OTP-29.1.1 asn1ct:compile("source/WireExample.asn1",
        // [ber,legacy_erlang_types,noobj,{outdir,"erl"}]), followed by
        // compile:file("erl/WireExample.erl",[binary,deterministic]).
        const string options = """[{i,"erl"},ber,legacy_erlang_types,noobj,{outdir,"erl"},{i,"."},{i,"source"}]""";
        string target = Path.Combine(root, "erl");
        Asn1BerErlangWriter.Write(new Asn1BerSchema(Schema), target, options);
        string source = Path.Combine(target, Module + ".erl");
        string header = Path.ChangeExtension(source, ".hrl");
        if (Hash(header) != "507ca6e69739830d376c677af54be6f46af0a9167e611f06e16c090141aa3d61"
            || Hash(source) != "29dc34a8e70a25a40015446e3c08f8ea0b2aa1801b50bf5356f8b4540ab25614")
        {
            throw new InvalidOperationException(WrongRule);
        }

        BeamOtpImageChecks.Require(
            CodeGeneration.CompileBeamFile(source),
            "0f729e151212a6a6432eb0eb43a3ce2b48d714036f664436d8abd0a2d85e0ba4"
        );

        static string Hash(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
    }

    private static void CheckSchema(string root)
    {
        const string application = "eldap-1.3.1";
        string app = Path.Combine(root, application);
        string folder = Directory.CreateDirectory(Path.Combine(app, "asn1")).FullName;
        CheckOutput(root);

        string report = Path.Combine(root, "result");
        string file = Path.Combine(folder, Module + ".asn1");
        File.WriteAllText(file, Schema);
        if (OtpAsn1Source.Generate(
            application,
            app,
            Module,
            report
        ) is not { } output || Path.GetFileName(output.Source) != Module + ".erl"
            || !output.Profile.SourcePath.EndsWith("/../ebin/WireExample.erl", StringComparison.Ordinal)
            || string.Equals(Path.GetDirectoryName(output.Source), folder, StringComparison.OrdinalIgnoreCase)
            || File.ReadAllText(file) != Schema)
        {
            throw new InvalidOperationException(WrongRule);
        }

        _ = CodeGeneration.CompileBeamFile(output.Source, buildProfile: output.Profile);
        File.WriteAllText(file, Schema.Replace(Module, "Other", StringComparison.Ordinal));
        try
        {
            _ = OtpAsn1Source.Generate(
                application,
                app,
                Module,
                report
            );
        }
        catch (InvalidOperationException error) when (error.Message == BeamCorpusDiagnostics.DifferentSchema(Module, "Other"))
        {
            return;
        }

        throw new InvalidOperationException(WrongRule);
    }
}
