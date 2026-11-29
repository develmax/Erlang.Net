using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamSourcePassCompilerChecks
{
    internal const string TestName = "compiler/beam/source-passes-use-release-forms-and-metadata";
    private const string Module = "beam_pass_source_fixture";
    private const string LogicalSource = "/build/lib/fixture/src/beam_pass_source_fixture.erl";
    private const string Mismatch = "The pass compiler must emit the release metadata from the source profile.";
    private const string ExternalLiteralMismatch = "The pass compiler must preserve an external function literal without resolving it.";
    private const string Unrejected = "The pass compiler accepted a mismatched source file.";
    private const string Source = """
        -module(beam_pass_source_fixture).
        -export([run/0]).
        run() -> source_value.
        """;

    internal static async Task Run()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("erlang-source-pass-");
        string path = Path.Combine(directory.FullName, Module + ".erl");
        try
        {
            await File.WriteAllTextAsync(path, Source);
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                LogicalSource,
                "/build",
                [],
                [],
                RecordedCompileOptions: [Term.A("debug_info")]
            );
            byte[] initial = CodeGeneration.CompileBeamFile(
                path,
                null,
                null,
                profile
            );
            CheckExternalFunctionLiteral(initial);
            string passSource = $$"""
                -module(compile).
                -export([noenv_forms/2]).
                noenv_forms([{attribute, _, file, _}, {attribute, _, module, {{Module}}} | _], Options) ->
                    Parent = self(),
                    Worker = spawn_link(fun () ->
                        Flags = ets:new(inline_flags, [set, private]),
                        true = ets:insert(Flags, {pending, 2}),
                        Count = ets:update_counter(Flags, pending, {2, -1}),
                        true = ets:delete(Flags),
                        Parent ! {self(), Count}
                    end),
                    receive {Worker, 1} -> ok end,
                    case lists:member({source, "{{LogicalSource}}"}, Options) of
                        true -> {ok, {{Module}}, <<{{string.Join(",", initial)}}>>};
                        false -> {error, wrong_profile, []}
                    end;
                noenv_forms(_, _) -> {error, missing_forms, []}.
                """;

            await using var compiler = await BeamSourcePassCompiler.CreateAsync([new Parser(passSource).ParseModule()]);
            foreach (BeamReleaseBuildProfile options in new[]
                {
                    profile,
                    profile with { EmitAbstractCode = false, RecordedCompileOptions = [] }
                })
            {
                byte[] expected = CodeGeneration.CompileBeamFile(
                    path,
                    null,
                    null,
                    options
                );
                byte[] actual = await compiler.CompileFileAsync(
                    path,
                    null,
                    null,
                    options
                );
                if (!actual.AsSpan().SequenceEqual(expected))
                {
                    throw new InvalidOperationException(Mismatch);
                }
            }

            await CheckLinkedWorkerFailure(path, profile);
            await CheckPassSourceGeneration(directory.FullName);
            await CheckDeferredTransform(path, profile);

            await File.WriteAllTextAsync(path, Source.Replace(Module, "other", StringComparison.Ordinal));
            try
            {
                _ = await compiler.CompileFileAsync(
                    path,
                    null,
                    null,
                    profile
                );
            }
            catch (NotSupportedException error) when (error.Message == BeamEmissionFormat.ModuleFileMismatch)
            {
                return;
            }

            throw new InvalidOperationException(Unrejected);
        }
        finally
        {
            File.Delete(path);
            directory.Delete();
        }
    }

    private static void CheckExternalFunctionLiteral(byte[] image)
    {
        var function = new FunctionTerm(
            new ExternalFunctionIdentity(Term.A("erlang"), Term.A("abs"), 1),
            (_, arguments) => ValueTask.FromResult(arguments[0])
        );
        byte[] external = ExternalTermFormat.Encode(function);
        using var table = new MemoryStream();
        BeamContainerWriter.Word(table, 0);
        BeamContainerWriter.Word(table, 1);
        BeamContainerWriter.Word(table, external.Length);
        table.Write(external);
        byte[] literals = table.ToArray();
        var chunks = Chunks(Read(image, null)).Where(chunk => chunk.Id != BeamEmissionFormat.LiteralsChunk);
        byte[] assembled = BeamContainerWriter.Write([.. chunks, (BeamEmissionFormat.LiteralsChunk, literals)]);
        byte[] result = BeamContainerWriter.WritePassModule(assembled, false, new BeamModuleMetadata([], null));
        object structure = Read(
            result,
            new EtfDecodeOptions
            {
                ExternalFunctionFactory = (identity, _) => new FunctionTerm(identity, (_, arguments) => ValueTask.FromResult(arguments[0]))
            }
        );
        var restored = ((IReadOnlyList<Term>)BeamBinaryHostAccess.Property(structure, "Literals")).Single();
        if (!Chunks(structure).Single(chunk => chunk.Id == BeamEmissionFormat.LiteralsChunk).Payload.AsSpan().SequenceEqual(literals)
            || restored is not FunctionTerm callable || callable.ExternalIdentity != function.ExternalIdentity)
        {
            throw new InvalidOperationException(ExternalLiteralMismatch);
        }

        static object Read(byte[] bytes, EtfDecodeOptions? options) => BeamBinaryHostAccess.Call(
            BeamBinaryHostAccess.Type("BeamStructureReader"),
            "Read",
            new ReadOnlyMemory<byte>(bytes),
            options
        );

        static IEnumerable<(string Id, byte[] Payload)> Chunks(object structure) =>
            ((System.Collections.IEnumerable)BeamBinaryHostAccess.Property(structure, "Chunks")).Cast<object>()
                .Select(chunk => (
                    (string)BeamBinaryHostAccess.Property(chunk, "Id"),
                    ((ReadOnlyMemory<byte>)BeamBinaryHostAccess.Property(chunk, "Payload")).ToArray()
                ));
    }

    private static async Task CheckPassSourceGeneration(string directory)
    {
        const string source = """
            -module(generated_pass_fixture).
            -export([value/0]).
            -include("pass_fixture.hrl").
            value() -> ?PASS_VALUE.
            """;
        string input = Path.Combine(directory, "generated_pass_fixture.erl");
        string header = Path.Combine(directory, "pass_fixture.hrl");
        try
        {
            await File.WriteAllTextAsync(input, source);
            await File.WriteAllTextAsync(header, "-define(PASS_VALUE, expanded_pass_dependency).");
            string generated = CodeGeneration.CompileModuleFile(input, includeDirectories: [directory]);
            if (!generated.Contains("Term.A(\"expanded_pass_dependency\")", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The generated pass ignored a source include.");
            }
        }
        finally
        {
            File.Delete(input);
            File.Delete(header);
        }
    }

    private static async Task CheckDeferredTransform(string path, BeamReleaseBuildProfile profile)
    {
        const string transformSource = """
            -module(beam_pass_transform_fixture).
            -export([parse_transform/2]).
            parse_transform([{attribute, _, file, _}, {attribute, _, module, _},
                             {attribute, _, compile, {parse_transform, beam_pass_transform_fixture}} | Tail], _) ->
                [] = init:get_arguments(),
                Tail.
            """;
        const string declaration = "-compile({parse_transform, beam_pass_transform_fixture}).";
        const string replacement = "transformed_value";
        var rawProfile = profile with { RecordedDebugOptions = [Term.A("deterministic")] };
        await File.WriteAllTextAsync(path, Source.Replace("source_value", replacement, StringComparison.Ordinal));
        byte[] raw = CodeGeneration.CompileBeamFile(
            path,
            null,
            null,
            rawProfile
        );
        byte[] expected = CodeGeneration.CompileBeamFile(
            path,
            null,
            null,
            profile
        );
        string compilerSource = $$"""
            -module(compile).
            -export([noenv_forms/2]).
            noenv_forms(Forms, Options) ->
                [_ | _] = beam_pass_transform_fixture:parse_transform(Forms, Options),
                {ok, {{Module}}, <<{{string.Join(",", raw)}}>>}.
            """;
        var pass = new Parser(compilerSource).ParseModule();
        var transform = new Parser(transformSource).ParseModule();
        await File.WriteAllTextAsync(path, Source.Replace("-export", declaration + "\n-export", StringComparison.Ordinal));
        try
        {
            await using var compiler = await BeamSourcePassCompiler.CreateAsync([pass, transform]);
            byte[] candidate = await compiler.CompileFileAsync(
                path,
                null,
                null,
                profile
            );
            if (!expected.AsSpan().SequenceEqual(candidate))
            {
                throw new InvalidOperationException("The compiler must retain transformed debug forms and release debug options.");
            }

            await using var missingTransform = await BeamSourcePassCompiler.CreateAsync([pass]);
            try
            {
                await missingTransform.CompileFileAsync(
                    path,
                    null,
                    null,
                    profile
                );
            }
            catch (CompileException error) when (error.Code == CompilerDiagnosticCodes.UnsupportedSyntax)
            {
                return;
            }

            throw new InvalidOperationException("The compiler admitted an unavailable parse transform.");
        }
        finally
        {
            await File.WriteAllTextAsync(path, Source);
        }
    }

    private static async Task CheckLinkedWorkerFailure(string path, BeamReleaseBuildProfile profile)
    {
        const string passSource = """
            -module(compile).
            -export([noenv_forms/2]).
            noenv_forms(_, _) ->
                spawn_link(fun () -> exit(source_pass_worker_failed) end),
                receive finished -> {error, unexpected_reply, []} end.
            """;
        await using var compiler = await BeamSourcePassCompiler.CreateAsync([new Parser(passSource).ParseModule()]);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            _ = await compiler.CompileFileAsync(
                path,
                null,
                null,
                profile,
                limit.Token
            );
        }
        catch (InvalidOperationException error) when (error.Message.Contains("source_pass_worker_failed", StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidOperationException("The pass compiler lost the linked worker exit reason.");
    }
}
