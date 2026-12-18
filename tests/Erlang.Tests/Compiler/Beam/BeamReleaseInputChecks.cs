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
        const string preloaded = "erts-17.1";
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
            "ef23c59efe33ff3a227fac655e8454e92607fd734445048e2c4802e4702945c1",
            ["ber"]
        );
        Verify(
            inputPacket,
            "Packet",
            "ec73a8170bb33b5f90b3da719abd695f86bb6a5c1bee480938be67cdd8b00b41",
            ["per"]
        );
        Verify(
            inputPacket,
            "Packet",
            "8be4c53b6272b9bcf200c639d8f17a6ab537acd902f09155e53fbc6fb9a07b68",
            ["uper"]
        );
        Verify(
            inputPacket,
            "Packet",
            "fb9ded2a6ae27c387dc9299eaf2ec3cb88ea69c02d9e72828a98491e16b3af04",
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

        CheckOptions("248204814c3e0b36c4d5e8e2eb71957ade3699f90195d4ef9a4b7dc75c38191f", "ber", "der");
        CheckOptions("4f656eaac2c03dff9a83ef5e9ec9f41927eb2c57143ae2953cbb210948f958d6", "per", "maps");
        CheckOptions(
            "23905a5cfa87d0753c36afaae38372981438d5b17f49c01ccb9dae59622f53a0",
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
            "f376c791a5bc2b3a47af9868ec12c1406892abc6932c946f905c5f1fe22da42f",
            ["ber"]
        );
        Verify(
            inputLabels,
            "Labels",
            "f8f6701313390d2a1b614973b288c57f5cffa0ba8aa0b735d5d40d014e29e9c8",
            ["per"]
        );
        Verify(
            inputLabels,
            "Labels",
            "96c1c2042a008da38678da29963a9d7bed134a772db47940cd3495eda4c57d00",
            ["uper"]
        );
        Verify(
            inputLabels,
            "Labels",
            "5585630bea584a8396c65e00849de3db8d6674bf6b1c3cbf592be0332294c84d",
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
            "b7cbf19d2b3226f4c562d4a1a858cfaa301306821a3a7e5839970b31d52489e9",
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
            "893ad449be775506c20e63910f80b1e7a19432afded2e04eac0b4543a4e82277"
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
            "f7b14a7e2894024b618034f681e62bb6646358e26123f8d820a41d37095a495b"
        );
        Compile(
            "Catalog",
            "Catalog DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nEntry {T} ::= SEQUENCE {id INTEGER (0..65535), payload T, ...}\nPage ::= SEQUENCE (SIZE(1..16)) OF Entry {UTF8String}\nFlag ::= BIT STRING {red(0),blue(1),green(7)} (SIZE (8))\nMessage ::= CHOICE { entries Page, flags Flag, ..., raw OCTET STRING }\nEND\n",
            "d5185747506b6bcec280bbb367583e16c707fb9a65948bc773b6a89ae1a7e15f"
        );
        Compile(
            "Tree",
            "Tree DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nNode ::= SEQUENCE { key INTEGER, children SEQUENCE OF Node OPTIONAL, ..., version INTEGER DEFAULT 1 }\nEND\n",
            "dbc5c81a4aa36488afe460ce4b408378752521188974b095aa9051d8be8fee51"
        );
        Compile(
            "Base",
            "Base DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nAmount ::= INTEGER (1..100)\nEND\n",
            "c9a4e70e70373521096223676660ee80cca8804fdc311a9e495197b825317843"
        );
        Compile(
            "Middle",
            "Middle DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Amount FROM Base;\nQuantity ::= SEQUENCE { count Amount }\nEND\n",
            "7de75311a8b835f7434603b2a89f35b9b6d29012b6026d7fc598a65298caf23c"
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
                ? "0ed21f84600720bc6587418e5eab31e4ffb83ad4d434e0aa3a4c32659cb24071"
                : "fc01f4c335ffffd994d69ceccc054b0720315a5adfb857e2ad0d74f0df8b36be";
            BeamOtpImageChecks.Require(selected["Middle.erl"], expected);
        }

        Compile(
            "Outer",
            "Outer DEFINITIONS AUTOMATIC TAGS ::= BEGIN\nIMPORTS Quantity FROM Middle;\nMessage ::= SEQUENCE { item Quantity }\nEND\n",
            "893ad449be775506c20e63910f80b1e7a19432afded2e04eac0b4543a4e82277"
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
        BeamOtpImageChecks.Require(openResult["Outer.erl"], "a807f27d5fedfcfd5727f24cd54f60194ab0de153f7fc1f608b1d59994321a3b");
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
        BeamOtpImageChecks.Require(partial["Outer.erl"], "a807f27d5fedfcfd5727f24cd54f60194ab0de153f7fc1f608b1d59994321a3b");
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
        BeamOtpImageChecks.Require(generated["Large.erl"], "62dc3c9efdcd8b96aebb4ab84bcd18e9b373ec7daa4106ca40a28511f1ee1c00");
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

        BeamOtpImageChecks.Require(Import(), "cd1c27000d67367983399f1e23ac668c00214670fb5f0fc8f7137a9bcb4c8062");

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
