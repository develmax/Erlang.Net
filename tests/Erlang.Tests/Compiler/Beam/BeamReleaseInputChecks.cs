using Erlang;
using System.Security.Cryptography;
using Erlang.Compiler;
using Erlang.Compiler.Passes;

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
            CheckMakeVariables();
            CheckSchema(temporary.FullName);
            CheckBerVariants(temporary.FullName);
            CheckImports(temporary.FullName);
            CheckEncodingRules(temporary.FullName);
            CheckDatabases(temporary.FullName);
            CheckLargeRecord();
            CheckInstructionSpine();
        }
        finally
        {
            temporary.Delete(recursive: true);
        }

        return Task.CompletedTask;
    }

    private static void CheckErlangInputs(string root)
    {
        const string preloaded = "erts-17.1.4";
        string certificates = OtpWindowsPublicKeyIncludePaths.Application;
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

    private static void CheckMakeVariables()
    {
        const string input = """
            ERL_COMPILE_FLAGS += +warn_unused_vars
            include $(ERL_TOP)/make/$(TARGET)/otp.mk
            FLAVOR = release
            LIB_VER = 3.2
            INCLUDE = ../first
            EXTRA = -I $(INCLUDE) -I../second/
            ifeq ($(FLAVOR),release)
              ERL_COMPILE_FLAGS += $(EXTRA) -DNUMBER=7 -DVERSION=\"$(LIB_VER)\"
              ifneq ($(DISABLE_EXTRA),yes)
                ERL_COMPILE_FLAGS += +warn_unused_import
              endif
            else
              ERL_COMPILE_FLAGS += -Ddebug
            endif
            INCLUDE = ../renamed
            """;
        var build = new OtpBuildRules(input);
        var profile = OtpWindowsReleaseProfiles.Profile(
            build,
            "1.0",
            "/build/src",
            "unrelated.erl"
        );
        if (!profile.IncludeDirectories.SequenceEqual(["/build/src/../renamed", "/build/src/../second"])
            || profile.RecordedDefinitions is not { } defs
            || !defs.Keys.SequenceEqual(["VERSION", "NUMBER"])
            || !defs["NUMBER"].Equals(Term.I(7)) || !defs["VERSION"].Equals(Term.String("3.2"))
            || profile.WarningOptions[0] != "warn_unused_vars"
            || profile.WarningOptions[^1] != "warn_unused_import"
            || profile.RecordedDebugOptions is null)
        {
            throw new InvalidOperationException(WrongRule);
        }

        var alternate = new OtpBuildRules(input.Replace("FLAVOR = release", "FLAVOR = debug", StringComparison.Ordinal));
        if (!alternate.Flags.Contains("-Ddebug") || alternate.Flags.Contains("+warn_unused_import")
            || alternate.Flags.Any(flag => flag.StartsWith("-I", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(WrongRule);
        }

        try
        {
            _ = new OtpBuildRules("A = $(B)\nB = $(A)\nERL_COMPILE_FLAGS = $(A)").Flags;
        }
        catch (InvalidDataException error) when (error.Message == BeamCorpusDiagnostics.InvalidRecipe)
        {
            return;
        }

        throw new InvalidOperationException(WrongRule);
    }

    private static void CheckMakeTargets()
    {
        static BeamReleaseBuildProfile Find(string app, string path) =>
            OtpWindowsReleaseProfiles.FindForSource(app, "lib/" + app + "/" + path)
                ?? throw new InvalidOperationException(WrongRule);

        var normal = Find("compiler-10.0.10", "src/renamed.erl");
        var parser = Find("compiler-10.0.10", "src/core_parse.erl");
        var assembler = Find("compiler-10.0.10", "src/beam_asm.erl");
        var definitions = Find("kernel-11.0.6", "src/erl_epmd.erl").RecordedDefinitions;
        var moved = new OtpMakeTargets("VSN = 3.1\n$(EBIN)/renamed.$(EMULATOR): renamed.erl\n\t$(V_ERLC) $(subst +inline,,$(ERL_COMPILE_FLAGS)) -I../other -DA=1 -DVERSION='\"$(VSN)\"' $<")
            .Apply("renamed", normal);
        if (!normal.WarningOptions.Contains("inline") || parser.WarningOptions.Contains("inline")
            || normal.RecordedDefinitions is not null
            || assembler.RecordedDefinitions?["COMPILER_VSN"].Equals(Term.String("10.0.10")) != true
            || definitions?.Count != 5 || definitions.Keys.First() != "erlang_daemon_port" || !definitions["epmd_port_no"].Equals(Term.I(4369))
            || moved.WarningOptions.Contains("inline")
            || moved.RecordedDefinitions?.Keys.First() != "VERSION"
            || !moved.IncludeDirectories.Last().EndsWith("/../other", StringComparison.Ordinal)
            || moved.RecordedDefinitions?["VERSION"].Equals(Term.String("3.1")) != true)
        {
            throw new InvalidOperationException(WrongRule);
        }

        const string application = "inets-9.8.3";
        var server = Find(application, "src/http_server/renamed.erl");
        var client = Find(application, "src/http_client/renamed.erl");
        var unrelated = Find(application, "src/http_client/httpd_acceptor_sup.erl");
        if (server.PreprocessorDefinitions?.ContainsKey("SERVER_SOFTWARE") != true
            || client.PreprocessorDefinitions?.ContainsKey("SERVER_SOFTWARE") == true
            || unrelated.WorkingDirectory != client.WorkingDirectory
            || !unrelated.IncludeDirectories.SequenceEqual(client.IncludeDirectories)
            || OtpWindowsReleaseProfiles.FindForSource(application, "renamed.erl") is not null
            || OtpWindowsReleaseProfiles.FindForSource(application, "lib/wx-2.7.1/src/renamed.erl") is not null)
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

        const string wx = "wx-2.7.1";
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
        if (Hash(header) != "d0ddd206e13b6d399ae6eda8c255a1bbcdab82af409f536463d9b01d691e6739"
            || Hash(source) != "2c18e275d99a4365c1e37acb53060d2e471ff409bb00d67d191fd6cb924eb449")
        {
            throw new InvalidOperationException(WrongRule);
        }

        BeamOtpImageChecks.Require(
            CodeGeneration.CompileBeamFile(source),
            "9b487f5adf9c509906d968213218cd61640501c39d1832e0c2309d3dc691603b"
        );

        static string Hash(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
    }

    private static void CheckEncodingRules(string root)
    {
        // OTP 29.1.1 asn1ct:compile with noobj followed by deterministic compile:file.
        string schemas = Directory.CreateDirectory(Path.Combine(root, "schemas")).FullName;
        string inputPacket = Path.Combine(schemas, "Packet.asn1");
        File.WriteAllText(
            inputPacket,
            "Packet DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nEnvelope ::= SEQUENCE { version INTEGER (1..127) DEFAULT 1, kind CHOICE { data OCTET STRING, done NULL }, flags BIT STRING (SIZE (8)) OPTIONAL, entries SEQUENCE (SIZE(0..8)) OF INTEGER (0..255) }\nEND\n"
        );
        Verify(
            inputPacket,
            "Packet",
            "ff2a1c87e50c62a6588f50998a79e7edeac993b874ebbfc5f697852856e9ba4d",
            ["ber"]
        );
        Verify(
            inputPacket,
            "Packet",
            "01a2556cfcacd26ad676fc1538cadaf856a7b28d5a6b8ebc918a1dac0ecf8383",
            ["per"]
        );
        Verify(
            inputPacket,
            "Packet",
            "7fac8977fb201cef4715de10c7361cb3a20f97b1746b408b754bc71b0762e633",
            ["uper"]
        );
        Verify(
            inputPacket,
            "Packet",
            "6ebffa6daa8c7ffebddcd42803cf569824a2b08d20510f3c73e8c1314323728d",
            ["jer"]
        );

        // Keep the logical include path identical to the native fixture.
        void CheckOptions(string hash, params string[] settings)
        {
            string destination = Path.Combine(root, hash);
            OtpAsn1Source.Write(
                "Packet.asn1",
                new Dictionary<string, string> { ["Packet.asn1"] = File.ReadAllText(inputPacket) },
                destination,
                [.. settings.Select(name => Term.A(name)), Term.A("noobj"), Term.Tuple(Term.A("outdir"), Term.String(".")), Term.Tuple(Term.A("i"), Term.String("inc"))]
            );
            BeamOtpImageChecks.Require(CodeGeneration.CompileBeamFile(Path.Combine(destination, "Packet.erl")), hash);
        }

        CheckOptions("02a6b1f26496e2b840b342e123aa000b03db287132045ffe25892f7c1b4c47d7", "ber", "der");
        CheckOptions("67310d15cca1beaf0d56bbc5f1dc28372aa9dba140126ba4a39966d251247cf1", "per", "maps");
        CheckOptions(
            "c461c1d5fabe2a2d251ff667797bd7275fb21be3178f35f7fbcb5db03b5304ad",
            "ber",
            "undec_rest",
            "no_ok_wrapper"
        );
        string inputLabels = Path.Combine(schemas, "Labels.asn1");
        File.WriteAllText(
            inputLabels,
            "Labels DEFINITIONS EXPLICIT TAGS ::= BEGIN\nPacket ::= SET { id [2] INTEGER, name [1] UTF8String OPTIONAL, codes [0] SET OF OBJECT IDENTIFIER }\nEND\n"
        );
        Verify(
            inputLabels,
            "Labels",
            "615a7a985989bfc655737652e62c95201358817b9973bfac82d5817bf0ef0210",
            ["ber"]
        );
        Verify(
            inputLabels,
            "Labels",
            "9267d82aa3a474c8f9d8699a8d17b553d662c5f28949ce9764383968875a1670",
            ["per"]
        );
        Verify(
            inputLabels,
            "Labels",
            "79a95fe938f196dce9f3172a270cb49bc95d1b981f4e27194b4505fa9096ebaf",
            ["uper"]
        );
        Verify(
            inputLabels,
            "Labels",
            "a283fef1482c14cea731c00317ae50846e050dae9f9e6c90c53ab96756fb3e44",
            ["jer"]
        );

        string inputBundle = Path.Combine(schemas, "Bundle.set.asn");
        File.WriteAllText(Path.Combine(schemas, "Base.asn1"), "Base DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nAmount ::= INTEGER (1..100)\nEND\n");
        File.WriteAllText(inputBundle, "Base.asn1\nMiddle.asn1\nOuter.asn1\n");
        File.WriteAllText(
            Path.Combine(schemas, "Middle.asn1"),
            "Middle DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Amount FROM Base;\nQuantity ::= SEQUENCE { count Amount }\nEND\n"
        );
        File.WriteAllText(
            Path.Combine(schemas, "Outer.asn1"),
            "Outer DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Quantity FROM Middle;\nMessage ::= SEQUENCE { item Quantity }\nEND\n"
        );
        Verify(
            inputBundle,
            "Bundle",
            "f3cde52c5c6a33d19684fa0a7c7686b78283bbe59908700195eaa1ccd16c46b8",
            ["ber"]
        );
        File.Delete(Path.Combine(schemas, "Base.asn1"));
        File.Delete(Path.Combine(schemas, "Middle.asn1"));
        File.Delete(Path.Combine(schemas, "Outer.asn1"));

        string inputOuter = Path.Combine(schemas, "Outer.asn1");
        string includes = Directory.CreateDirectory(Path.Combine(schemas, "inc")).FullName;
        File.WriteAllText(Path.Combine(includes, "Base.asn1"), "Base DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nAmount ::= INTEGER (1..100)\nEND\n");
        File.WriteAllText(
            Path.Combine(includes, "Middle.asn1"),
            "Middle DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Amount FROM Base;\nQuantity ::= SEQUENCE { count Amount }\nEND\n"
        );
        File.WriteAllText(
            inputOuter,
            "Outer DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Quantity FROM Middle;\nMessage ::= SEQUENCE { item Quantity }\nEND\n"
        );
        string outer = Path.Combine(root, "Outer");
        OtpAsn1Source.Write(
            "Outer.asn1",
            new Dictionary<string, string>
            {
                ["Outer.asn1"] = File.ReadAllText(inputOuter),
                ["inc/Middle.asn1"] = File.ReadAllText(Path.Combine(includes, "Middle.asn1")),
                ["inc/Base.asn1"] = File.ReadAllText(Path.Combine(includes, "Base.asn1"))
            },
            outer,
            [Term.A("ber"), Term.A("noobj"), Term.Tuple(Term.A("outdir"), Term.String(".")), Term.Tuple(Term.A("i"), Term.String("inc"))]
        );
        BeamOtpImageChecks.Require(
            CodeGeneration.CompileBeamFile(Path.Combine(outer, "Outer.erl")),
            "1dde18e67a0916bc8f9e1d7daab01dd9fb2aed4c5c87cdc078088c7aad8f5612"
        );

        void Verify(
            string input,
            string name,
            string hash,
            string[] flags
        )
        {
            string output = Path.Combine(root, name, flags[0]);
            OtpAsn1Source.GenerateFiles(input, output, flags);
            BeamOtpImageChecks.Require(CodeGeneration.CompileBeamFile(Path.Combine(output, name + ".erl")), hash);
        }

        try
        {
            OtpAsn1Source.GenerateFiles(inputPacket, root, ["ber", "-I"]);
        }
        catch (ArgumentException error) when (error.Message == BeamCorpusDiagnostics.GenerateAsn1Usage)
        {
            return;
        }

        throw new InvalidOperationException(WrongRule);
    }

    private static void CheckDatabases(string root)
    {
        string output = Directory.CreateDirectory(Path.Combine(root, "databases")).FullName;
        var databases = new Dictionary<string, byte[]>();
        var sources = new Dictionary<string, string>();
        Term[] flags =
        [
            Term.A("ber"),
            Term.A("noobj"),
            Term.Tuple(Term.A("outdir"), Term.String(".")),
            Term.Tuple(Term.A("i"), Term.String("inc"))
        ];

        void Compile(string name, string text, string expected)
        {
            sources.Clear();
            string input = name + ".asn1";
            sources.Add(input, text);
            var generated = Asn1Compiler.Generate(
                input,
                sources,
                flags,
                databases,
                null
            );
            foreach (var file in generated)
            {
                File.WriteAllBytes(Path.Combine(output, file.Key), file.Value);
            }

            string database = name + ".asn1db";
            databases.Add("inc/" + database, File.ReadAllBytes(Path.Combine(output, database)));
            BeamOtpImageChecks.Require(CodeGeneration.CompileBeamFile(Path.Combine(output, name + ".erl")), expected);
        }

        Compile(
            "Objects",
            "Objects DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nITEM ::= CLASS { &id INTEGER UNIQUE, &Type } WITH SYNTAX { &Type IDENTIFIED BY &id }\nItems ITEM ::= { { INTEGER IDENTIFIED BY 1 } | { UTF8String IDENTIFIED BY 2 }, ... }\nMessage ::= SEQUENCE { key ITEM.&id({Items}), value ITEM.&Type({Items}{@key}) }\nEND\n",
            "e6a876d392d0923fe85f4dcea1395b78cf2e5a0dd03616ce3fae0473ed0a17e8"
        );
        Compile(
            "Catalog",
            "Catalog DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nEntry {T} ::= SEQUENCE {id INTEGER (0..65535), payload T, ...}\nPage ::= SEQUENCE (SIZE(1..16)) OF Entry {UTF8String}\nFlag ::= BIT STRING {red(0),blue(1),green(7)} (SIZE (8))\nMessage ::= CHOICE { entries Page, flags Flag, ..., raw OCTET STRING }\nEND\n",
            "0275945cbe6f41161c9d4be0034148ce0218bde93f08e1e69a4d68803ed4e550"
        );
        Compile(
            "Tree",
            "Tree DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nNode ::= SEQUENCE { key INTEGER, children SEQUENCE OF Node OPTIONAL, ..., version INTEGER DEFAULT 1 }\nEND\n",
            "72a032713de674cb9fa084ff84157bb0ccaf460ec74175755afd00a6c3d18879"
        );
        Compile(
            "Base",
            "Base DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nAmount ::= INTEGER (1..100)\nEND\n",
            "e5be4de7e96250504d75b562d30307364bbe33fb08c73f0b4246a8387c8bd83e"
        );
        Compile(
            "Middle",
            "Middle DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Amount FROM Base;\nQuantity ::= SEQUENCE { count Amount }\nEND\n",
            "0ba7acd2cc8b40b31d9ca8e97921e99ee56d46577d908cf2289f0301cdb4c3e3"
        );
        var modified = DateTime.UnixEpoch.AddDays(1);
        sources["inc/Base.asn1"] = "Base DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nAmount ::= INTEGER (1..95)\nEND\n";
        foreach (bool fresh in new[] { true, false })
        {
            var times = new Dictionary<string, DateTime>
            {
                ["inc/Base.asn1"] = modified,
                ["inc/Base.asn1db"] = fresh ? modified : modified.AddSeconds(-1)
            };
            var selected = Asn1Compiler.Generate(
                "Middle.asn1",
                sources,
                flags,
                databases,
                times
            );
            string expected = fresh
                ? "9e8d53d772172124ec7ae1d10c6d14a9a01000870e52b175f37c7c39c69e2fcb"
                : "4ecf83797d358876835eca2ef9c16623f75decd88e54ebf8b30b996f40ac8f61";
            BeamOtpImageChecks.Require(selected["Middle.erl"], expected);
        }

        Compile(
            "Outer",
            "Outer DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Quantity FROM Middle;\nMessage ::= SEQUENCE { item Quantity }\nEND\n",
            "1dde18e67a0916bc8f9e1d7daab01dd9fb2aed4c5c87cdc078088c7aad8f5612"
        );

        // Read-only disk_log accepts both OPENED and CLOSED headers.
        byte[] original = databases["inc/Middle.asn1db"];
        byte[] opened = (byte[])original.Clone();
        new byte[] { 6, 7, 8, 9 }.CopyTo(opened, 4);
        databases["inc/Middle.asn1db"] = opened;
        var openResult = Asn1Compiler.Generate(
            "Outer.asn1",
            sources,
            flags,
            databases,
            null
        );
        BeamOtpImageChecks.Require(openResult["Outer.erl"], "73d2427f665a8586bd1e6cd4ec1441805089b7a7b3ecfd929e9c694183dcface");
        databases["inc/Middle.asn1db"] = original;

        // OTP file2tab/1 keeps Quantity when only the final, unrelated
        // record is truncated. A broken header still makes the import fail.
        databases["inc/Middle.asn1db"] = databases["inc/Middle.asn1db"][..^1];
        var partial = Asn1Compiler.Generate(
            "Outer.asn1",
            sources,
            flags,
            databases,
            null
        );
        BeamOtpImageChecks.Require(partial["Outer.erl"], "73d2427f665a8586bd1e6cd4ec1441805089b7a7b3ecfd929e9c694183dcface");
        databases["inc/Middle.asn1db"][0] ^= 1;
        try
        {
            _ = Asn1Compiler.Generate(
                "Outer.asn1",
                sources,
                flags,
                databases,
                null
            );
        }
        catch (InvalidDataException error) when (error.Message.Contains("undefined_import,Quantity,Middle", StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidOperationException(WrongRule);
    }

    private static void CheckInstructionSpine()
    {
        // An imported ENUMERATED can expand into a long instruction list.
        // Exercise beam_z directly to keep the regression small and ordered.
        const int instructions = 50000;
        object input = PassPrimitives.From(Enumerable.Range(0, instructions)
            .Select(i => (object)new object[] { "label", (long)i }));
        object output = Pass_beam_z.Run_undo_renames_1(input);
        int expected = 0;
        foreach (object instruction in PassPrimitives.Each(output))
        {
            if (instruction is not object[] { Length: 2 } label || label[0] is not "label" || !label[1].Equals((long)expected))
            {
                throw new InvalidOperationException(WrongRule);
            }

            expected++;
        }

        if (expected != instructions)
        {
            throw new InvalidOperationException(WrongRule);
        }
    }

    private static void CheckLargeRecord()
    {
        const int entryCount = 4800;
        string entries = string.Join(",", Enumerable.Range(0, entryCount).Select(i => $"entry{i}({i})"));
        string schema = "Large DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nStates ::= ENUMERATED {" + entries + " }\nEND\n";
        Term[] options =
        [
            Term.A("ber"),
            Term.A("noobj"),
            Term.Tuple(Term.A("outdir"), Term.String(".")),
            Term.Tuple(Term.A("i"), Term.String("inc"))
        ];
        var generated = Asn1Compiler.Generate(
            "Large.asn1",
            new Dictionary<string, string> { ["Large.asn1"] = schema },
            options,
            new Dictionary<string, byte[]>(),
            null
        );
        BeamOtpImageChecks.Require(generated["Large.erl"], "1ecee05a668a39d8f47e4be6d2591c8bf70a4b35008615c99791187a14b965ae");
        var database = generated["Large.asn1db"];
        var inputs = new Dictionary<string, string>
        {
            ["Consumer.asn1"] = "Consumer DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS States FROM Large;\nResult ::= SEQUENCE { state States }\nEND\n"
        };

        byte[] Import() => Asn1Compiler.Generate(
            "Consumer.asn1",
            inputs,
            options,
            new Dictionary<string, byte[]> { ["inc/Large.asn1db"] = database },
            null
        )["Consumer.erl"];

        BeamOtpImageChecks.Require(Import(), "e9948c1f946050aeefb03cc895cd541803d018e3d8b484373c79f86b5bbe2c8e");

        // The pinned OTP dump contains an 84632-byte States term. disk_log
        // protects its big-endian size, not the payload, with a digest.
        const int statesSize = 84632;
        Span<byte> length = stackalloc byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, statesSize);
        int offset = database.AsSpan().IndexOf(MD5.HashData(length));
        if (offset < 0)
        {
            throw new InvalidOperationException(WrongRule);
        }

        database[offset] ^= 1;
        try
        {
            _ = Import();
        }
        catch (InvalidDataException error) when (error.Message.Contains("undefined_import,States,Large", StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidOperationException(WrongRule);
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
            "34a0421ca8c4e3cb187b40480a11046fd2eddae4f0179db18dd95de9c5f36e59"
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
            "2fab560ca64cadbb457805e3c3cf02b02000cf778083054e2059de671fe94425",
            "0b39041ff0161de900d2b676dd651e0df0351c7d0b91cb9e2be752567827120c",
            "cd2cf77f723058a5ff51bde4911aaea01d088b5c62bd0ee72755e3af5a2fac6e"
        );
        Check(
            "Bounded",
            "Bounded DEFINITIONS IMPLICIT TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER (1..8) }\nEND",
            "2ad7e3cff6a900c3debe27b706f8233cf858e404f2b1a76a84e5310e117eb253",
            "6f5444dd5bcb583eb87f3bfa00a9f16cb5adb0f8bcfb3635683fa8a08da0449d",
            "4d90e4d8742fd2df811eff423e95c574727e61d00d56d904cc9181a6980363dd"
        );
        Check(
            "Defaulted",
            "Defaulted DEFINITIONS IMPLICIT TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER DEFAULT 3 }\nEND",
            "a0f912197e05cc7e351b69afe63892b03bba83a29e8c54eaca70dbbeb78c3241",
            "f3b3bc6e3c5ff3711ea5402d3e17676edcf06d5f71ebbe080adad677fb90a02e",
            "fcdc28a5933662c7b12ae0529a944c8eb65baff995f1db9eb9f5660ff20e1dae"
        );
        Check(
            "Explicit",
            "Explicit DEFINITIONS EXPLICIT TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER }\nEND",
            "abe1c730465760e6d0b9133c0007b047ebf2f770d3f037d1962a7f289963ef45",
            "9b1c0cabf635a4bb17828af1ef2f1856e7f3a13b7352dabea1c3a6aa2870b573",
            "309b7076804c7a2433538574c4440dde96e775e9cad8a4bec1b0503b24c46912"
        );
        Check(
            "Ordinary",
            "Ordinary DEFINITIONS IMPLICIT TAGS ::= BEGIN\nPacket ::= SEQUENCE { count INTEGER, enabled BOOLEAN OPTIONAL }\nEND",
            "0752971c9e1bde97cd382c31dc8afec9a3303ee3a569c3ca5004313048ebe5ca",
            "82f253e39e3a6060bc535aff5d8f148e42eb9a3193159efff511889d4df68bc0",
            "4eb4c8e9cb0a9af075e91303f13fe64ed2a8e4af1ed6bdd287b5b4e3701b6035"
        );
        Check(
            "Unordered",
            "Unordered DEFINITIONS IMPLICIT TAGS ::= BEGIN\nPacket ::= SET { count INTEGER, enabled BOOLEAN }\nEND",
            "77a554ee97a6cf494ced596a05fd83b1f4f6869b0e56982cb7c90da93d0f205c",
            "4a98e803c1b8e40bd9e408c993fd2c8460b6ae4df889252ff5015a2f70f91b80",
            "3ede6638391f33a4fa1aa8272f2b6b3b2c78385e7911cf6127e5491059a6039b"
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
        const string application = "eldap-1.4";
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
