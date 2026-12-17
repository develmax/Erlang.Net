using Erlang;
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
            CheckBerVariants(temporary.FullName);
            CheckImports(temporary.FullName);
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

        var normal = Find("compiler-10.0.6", "src/renamed.erl");
        var parser = Find("compiler-10.0.6", "src/core_parse.erl");
        var assembler = Find("compiler-10.0.6", "src/beam_asm.erl");
        var definitions = Find("kernel-11.0.4", "src/erl_epmd.erl").RecordedDefinitions;
        var moved = new OtpMakeTargets("VSN = 3.1\n$(EBIN)/renamed.$(EMULATOR): renamed.erl\n\t$(V_ERLC) $(subst +inline,,$(ERL_COMPILE_FLAGS)) -I../other -DA=1 -DVERSION='\"$(VSN)\"' $<")
            .Apply("renamed", normal);
        if (!normal.WarningOptions.Contains("inline") || parser.WarningOptions.Contains("inline")
            || normal.RecordedDefinitions is not null
            || assembler.RecordedDefinitions?["COMPILER_VSN"].Equals(Term.String("10.0.6")) != true
            || definitions?.Count != 5 || definitions.Keys.First() != "erlang_daemon_port" || !definitions["epmd_port_no"].Equals(Term.I(4369))
            || moved.WarningOptions.Contains("inline")
            || moved.RecordedDefinitions?.Keys.First() != "VERSION"
            || !moved.IncludeDirectories.Last().EndsWith("/../other", StringComparison.Ordinal)
            || moved.RecordedDefinitions?["VERSION"].Equals(Term.String("3.1")) != true)
        {
            throw new InvalidOperationException(WrongRule);
        }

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
        string target = Path.Combine(root, "erl");
        const string input = "source/WireExample.asn1";
        OtpAsn1Source.Write(
            input,
            new Dictionary<string, string> { [input] = Schema },
            target,
            [Term.A("ber"), Term.A("legacy_erlang_types"), Term.A("noobj"), Term.Tuple(Term.A("outdir"), Term.String("erl"))]
        );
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

    private static void CheckImports(string root)
    {
        const string file = "Consumer.asn1";
        var inputs = new Dictionary<string, string>
        {
            [file] = "Consumer DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Amount FROM Base;\nMessage ::= SEQUENCE { value Amount }\nEND\n",
            ["Base.asn1"] = "Base DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nAmount ::= INTEGER (0..100)\nEND\n"
        };
        Term[] options = [Term.A("ber"), Term.A("legacy_erlang_types"), Term.A("noobj"), Term.Tuple(Term.A("outdir"), Term.String("."))];
        string directory = Path.Combine(root, "imports");
        OtpAsn1Source.Write(
            file,
            inputs,
            directory,
            options
        );
        BeamOtpImageChecks.Require(
            CodeGeneration.CompileBeamFile(Path.Combine(directory, "Consumer.erl")),
            "5ae40472f297a9d8f3bde2d97fca47c81c8b9b45d0a995efb0f68d9a46c42f5c"
        );

        inputs.Remove("Base.asn1");
        try
        {
            _ = Asn1Compiler.Generate(file, inputs, options);
        }
        catch (InvalidDataException error) when (error.Message.Contains("undefined_import,Amount,Base", StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidOperationException(WrongRule);
    }

    private static void CheckBerVariants(string root)
    {
        // OTP-29.1.1 asn1ct:compile(File, [ber,legacy_erlang_types,noobj,{outdir,"."}])
        // and compile:file(Source, [binary,deterministic]) in the same directory.
        Check(
            "Automatic",
            "Automatic DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER }\nEND",
            "c2b2635f30403192998f6b48f6b459cac6d68f5f20849e6442bdb1bec3ef0ee1",
            "624d417075ee98609e5bdd7d3d46a3deb2bad91ce21f0cb5c7e429b30b7e16a8",
            "e051eb72bcd8bc85233355f43a3e0ab8877020f8e24b26cbc207d0ddf6a19405"
        );
        Check(
            "Bounded",
            "Bounded DEFINITIONS IMPLICIT TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER (1..8) }\nEND",
            "1dc804a7163e9602d912eaaa7bebdb72745e626e71542e344db59627aa0518d4",
            "fe3a01d5d1ae3cc5da236b7a6089d404f214294733647c10f078e6c5ffafa15f",
            "37594e14d5e5e7efe914746586962d00f12b8a8799924f57a2a84c5ed7265fc4"
        );
        Check(
            "Defaulted",
            "Defaulted DEFINITIONS IMPLICIT TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER DEFAULT 3 }\nEND",
            "cc4313fa65a82bc3458395f03ec77e4c3296f9862ac297b7d052bfc227835a40",
            "d23c2e0d9378b66f0a04e547acf41aa14ee469d3c37a499186510a6b393eb08f",
            "671850969b5044990a80265068684b62754bb182d903cb9d7a33a8582e9e3cac"
        );
        Check(
            "Explicit",
            "Explicit DEFINITIONS EXPLICIT TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER }\nEND",
            "6a647d62f0ab8c389e5a7d9e0289bf79556ba9d8a57e48f5f4b61df7978f77a1",
            "b8e0ba5f7054b7398ade706bd9154934f84a099e698b219e7613286257082c38",
            "7c466562e5dd566b6fd92361e2746a46c505e9600a71363e0c2e0455d4107ea9"
        );
        Check(
            "Ordinary",
            "Ordinary DEFINITIONS IMPLICIT TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER, enabled BOOLEAN OPTIONAL }\nEND",
            "7d767d633d4c89ff7b6555d3cfce0bc732cccc01f8a5e96b5f8aad8c49fe6187",
            "37217acf254b6c4c36382a10f509f0819e9a0cc3547df3c53b28f4d35d51e111",
            "04bc3859de1ce2d9e4ea0d5d6f463af7c4ab0fc33956ba95755d824e23dccdf3"
        );
        Check(
            "Unordered",
            "Unordered DEFINITIONS IMPLICIT TAGS ::= BEGIN\nPacket ::= SET { count INTEGER, enabled BOOLEAN }\nEND",
            "18f3f2eaacf0ea644a25ed3d2a5a71d5d3226a93989db01560c11a49ed75c941",
            "da7c326f2142279a3b173934461040f327b2eba88ae700a021c9691463e45970",
            "4cf8396ebd2e43bc472084f46fd3303c26fdadfa9fe2c6dc2021ca00bfa5187a"
        );

        void Check(
            string name,
            string schema,
            string sourceHash,
            string headerHash,
            string beamHash
        )
        {
            string file = name + ".asn1";
            string directory = Path.Combine(root, name);
            OtpAsn1Source.Write(
                file,
                new Dictionary<string, string> { [file] = schema + "\n" },
                directory,
                [Term.A("ber"), Term.A("legacy_erlang_types"), Term.A("noobj"), Term.Tuple(Term.A("outdir"), Term.String("."))]
            );
            string source = Path.Combine(directory, name + ".erl");
            BeamOtpImageChecks.Require(File.ReadAllBytes(source), sourceHash);
            BeamOtpImageChecks.Require(File.ReadAllBytes(Path.ChangeExtension(source, ".hrl")), headerHash);
            BeamOtpImageChecks.Require(CodeGeneration.CompileBeamFile(source), beamHash);
        }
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
