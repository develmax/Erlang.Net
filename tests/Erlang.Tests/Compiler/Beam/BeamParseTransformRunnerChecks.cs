using Erlang.Compiler;
using static Erlang.Tests.BeamDocumentationEmissionChecks;

namespace Erlang.Tests;

internal static class BeamParseTransformRunnerChecks
{
    internal const string TestName = "compiler/beam/runs-generated-parse-transform-with-selected-dependencies";
    private const string Subject = "beam_transform_subject";
    private const string Transformer = "beam_fixture_transform";
    private const string Peer = "beam_fixture_transform_peer";
    private const string Marker = "transform_marker";
    private const string Option = "marker";
    private const string MissingOption = "missing_marker";
    private const string WrongForm = "Expected the selected peer to return the annotated attribute and the original forms.";
    private const string MissingError = "Expected the original Erlang parse transform exception.";
    private const string MissingDependency = "Expected the transformer startup to reject the undeclared peer import.";
    private const string StartupFailure = "Startup library selection failed: ";
    private const string UnsupportedImport = "The BEAM external import is outside the supported host subset";

    private const string TransformerSource = """
        -module(beam_fixture_transform).
        -export([parse_transform/2]).
        parse_transform(Forms, [{marker, Value}]) ->
            beam_fixture_transform_peer:insert(Forms, Value);
        parse_transform(_, []) ->
            throw(missing_marker).
        """;

    private const string PeerSource = """
        -module(beam_fixture_transform_peer).
        -export([insert/2]).
        insert(Forms, Value) ->
            [{attribute, {2,4}, transform_marker, {first, Value}} | Forms].
        """;

    private const string PathFailure = "Expected transform resolution in code path and directive order.";
    private const string PathSubject = """
        -module(path_subject).
        -compile([{parse_transform,path_first},{parse_transform,path_last}]).
        -export([value/0]).
        value() -> 1.
        """;

    private const string FirstSource = """
        -module(path_first).
        -export([parse_transform/2]).
        parse_transform(Forms, Opts) -> path_helper:rewrite(Forms, Opts).
        """;

    private const string LastSource = """
        -module(path_last).
        -export([parse_transform/2]).
        parse_transform([{function,F,value,0,[{clause,C,[],[],[{integer,I,41}]}]}|T], _O) ->
            [{function,F,value,0,[{clause,C,[],[],[{integer,I,42}]}]}|T];
        parse_transform([H|T], O) -> [H|parse_transform(T,O)];
        parse_transform([], _) -> [].
        """;

    private const string HelperSource = """
        -module(path_helper).
        -export([rewrite/2]).
        rewrite([{integer,A,1}|Tail], O) -> [{integer,A,41}|rewrite(Tail,O)];
        rewrite([H|T], O) -> [rewrite(H,O)|rewrite(T,O)];
        rewrite(T, O) when is_tuple(T) -> list_to_tuple(rewrite(tuple_to_list(T), O));
        rewrite(T, _) -> T.
        """;

    private static void CheckProfileMetadata(string root)
    {
        const string fixture = """
            -module(ordinal_probe).
            -prim(#{normal => 1, timeout => 2, true => 3}).
            -probe(#{zz_fixture_first_42 => 1, aa_fixture_second_42 => 2, desc => 3, callbacks => 4, messages => 5}).
            -export([value/0]).
            value() -> ok.
            """;
        string path = Path.Combine(root, "ordinal_probe.erl");
        File.WriteAllText(path, fixture + "\n");
        var profile = new BeamReleaseBuildProfile(
            "10.0.10",
            path,
            root,
            [],
            []
        );

        byte[] Compile(params Term[] flags) =>
            CodeGeneration.CompileBeamFile(
                path,
                buildProfile: profile with
                {
                    RecordedCompileOptions = [Term.A("debug_info"), .. flags],
                    RecordedDebugOptions = [Term.A("debug_info"), .. flags]
                }
            );

        static Term Info(byte[] image) => ExternalTermFormat.Decode(Chunks(image).Single(chunk => chunk.Id == "CInf").Data);

        Term version = Term.Tuple(Term.A("version"), Term.String(profile.CompilerVersion));
        Term extra = Term.Tuple(Term.A("extra"), Term.I(42));
        Term deterministic = Term.A("deterministic");
        byte[] regular = Compile();
        byte[] stable = Compile(deterministic);
        byte[] custom = Compile(deterministic, Term.Tuple(Term.A("compile_info"), Cons.From([extra])));
        if (!Info(stable).Equals(Cons.From([version])) || !Info(custom).Equals(Cons.From([version, extra]))
            || !Info(regular).Equals(Cons.From([
                version,
                Term.Tuple(Term.A("options"), Cons.From([Term.A("debug_info")])),
                Term.Tuple(Term.A("source"), Term.String(path))
            ])) || Chunks(Compile(Term.A("slim"))).Any(chunk => chunk.Id == "CInf"))
        {
            throw new InvalidOperationException("Unexpected compile_info properties for an explicit build profile.");
        }

        static bool FirstKeyPrecedesSecond(byte[] bytes)
        {
            int first = bytes.AsSpan().IndexOf("zz_fixture_first_42"u8);
            int second = bytes.AsSpan().IndexOf("aa_fixture_second_42"u8);

            return first >= 0 && first < second;
        }

        foreach (byte[] image in new[] { regular, stable })
        {
            byte[] attributes = Chunks(image).Single(chunk => chunk.Id == "Attr").Data;
            byte[] debug = RawEtf(Chunks(image).Single(chunk => chunk.Id == "Dbgi").Data);
            int truth = attributes.AsSpan().IndexOf("true"u8);
            int timeout = attributes.AsSpan().IndexOf("timeout"u8);
            int normal = attributes.AsSpan().IndexOf("normal"u8);
            if (truth < 0 || timeout <= truth || normal <= timeout)
            {
                throw new InvalidOperationException("Primordial atom order differs from make_tables.");
            }

            // OTP loads these atoms before scanning the two new keys. Their
            // relative order may already be fixed by another host module.
            int first = attributes.AsSpan().IndexOf("zz_fixture_first_42"u8);
            foreach (string key in new[] { "messages", "callbacks", "desc" })
            {
                int position = attributes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(key));
                if (position < 0 || position >= first)
                {
                    throw new InvalidOperationException("Boot atom registered after source atoms.");
                }
            }

            if (!FirstKeyPrecedesSecond(attributes) || FirstKeyPrecedesSecond(debug) != ReferenceEquals(image, regular))
            {
                throw new InvalidOperationException("Unexpected physical or deterministic map key order.");
            }
        }
    }

    private static async Task CheckCodePath(CancellationToken cancellation)
    {
        var directory = Directory.CreateTempSubdirectory("erlang-transform-path-");
        try
        {
            string root = directory.FullName;
            string fallback = Directory.CreateDirectory(Path.Combine(root, "next")).FullName;
            string source = Path.Combine(root, "path_subject.erl");
            File.WriteAllText(source, PathSubject + "\n");
            CheckProfileMetadata(root);

            static void Provider(string folder, string name, string body)
            {
                byte[] bytes = CodeGeneration.CompileBeamModule(body, name + ".erl");
                File.WriteAllBytes(Path.Combine(folder, name + ".beam"), bytes);
            }

            Provider(root, "path_first", FirstSource);
            Provider(root, "path_last", LastSource);
            Provider(fallback, "path_helper", HelperSource);
            var actual = await CodeGeneration.CompileBeamFileWithCodePathAsync(
                source, [root, fallback], cancellation: cancellation);

            // Pinned erlc +deterministic -pa <providers> on the same subject.
            BeamOtpImageChecks.Require(actual, "a8ac299902e1dd9638369c04abd5230f49296607e259b81bcbe6a7592dc174d6");
            await CheckLazyLoading(
                root,
                source,
                actual,
                cancellation
            );

            Provider(root, "path_helper", HelperSource.Replace("41", "11", StringComparison.Ordinal));
            var shadowed = await CodeGeneration.CompileBeamFileWithCodePathAsync(
                source, [root, fallback], cancellation: cancellation);
            var reordered = await CodeGeneration.CompileBeamFileWithCodePathAsync(
                source, [fallback, root], cancellation: cancellation);
            if (!actual.AsSpan().SequenceEqual(reordered) || shadowed.AsSpan().SequenceEqual(actual))
            {
                throw new InvalidOperationException(PathFailure);
            }

            try
            {
                _ = await CodeGeneration.CompileBeamFileWithCodePathAsync(
                    source, [fallback], cancellation: cancellation);
            }
            catch (CompileException)
            {
                return;
            }

            throw new InvalidOperationException(PathFailure);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task CheckLazyLoading(
        string root,
        string source,
        byte[] expected,
        CancellationToken cancellation
    )
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, "lazy")).FullName;

        void Put(string name, string body) => File.WriteAllBytes(
            Path.Combine(folder, name + ".beam"),
            CodeGeneration.CompileBeamModule(body, name + ".erl")
        );

        static string OnLoad(string body, string function) =>
            body.Replace("-export", "-on_load(init/0).\n-export", StringComparison.Ordinal) + "\ninit() -> " + function + ".\n";

        async Task RequireSame()
        {
            byte[] output = await CodeGeneration.CompileBeamFileWithCodePathAsync(
                source, [folder], cancellation: cancellation);
            if (!output.AsSpan().SequenceEqual(expected))
            {
                throw new InvalidOperationException(PathFailure);
            }
        }

        const string tableSource = """
            -module(path_first).
            -export([parse_transform/2]).
            parse_transform(Forms, Options) ->
                T = ets:new(marker_table, [set, private]),
                true = ets:insert(T, {input, Forms}),
                [{input, Forms}] = ets:lookup(T, input),
                true = ets:delete_all_objects(T),
                [] = ets:lookup(T, input),
                true = ets:delete(T),
                path_helper:rewrite(Forms, Options).
            """;
        Put("path_helper", HelperSource);
        Put("path_first", tableSource);
        Put("path_last", LastSource);
        await RequireSame();

        const string nestedSource = """
            -module(path_first).
            -export([parse_transform/2]).
            parse_transform(Forms, Opts) ->
                Flags = [strong_validation, return],
                {ok, path_subject, _} = compile:noenv_forms(Forms, Flags),
                Bad = [{attribute,1,module,invalid_nested},
                       {attribute,2,export,[{absent,0}]},{eof,3}],
                {error, [_|_], _} = compile:noenv_forms(Bad, Flags),
                path_helper:rewrite(Forms, Opts).
            """;
        Put("path_first", nestedSource);
        var nestedProfile = new BeamReleaseBuildProfile(
            "10.0.10",
            Path.GetFileName(source),
            root,
            [],
            [],
            RecordedCompileOptions: [Term.A("deterministic")],
            EmitAbstractCode: false
        )
        {
            UseManagedCompilerForTransforms = true
        };
        byte[] nested = await CodeGeneration.CompileBeamFileWithCodePathAsync(
            source,
            [folder],
            buildProfile: nestedProfile,
            cancellation: cancellation
        );
        if (!nested.AsSpan().SequenceEqual(expected))
        {
            throw new InvalidOperationException(PathFailure);
        }

        const string sharedFirst = """
            -module(path_first).
            -export([parse_transform/2]).
            parse_transform(Forms, Opts) ->
                undefined = put(first, self()),
                self() ! first,
                path_helper:rewrite(Forms, Opts).
            """;
        const string sharedLast = """
            -module(path_last).
            -export([parse_transform/2]).
            parse_transform(F, O) ->
                P = self(), P = erase(first),
                receive first -> rewrite(F, O) after 0 -> error(no_message) end.
            rewrite([{function,F,value,0,[{clause,C,[],[],[{integer,I,41}]}]}|T], _) ->
                [{function,F,value,0,[{clause,C,[],[],[{integer,I,42}]}]}|T];
            rewrite([H|T], O) -> [H|rewrite(T,O)];
            rewrite([], _) -> [].
            """;
        Put("path_helper", HelperSource);
        Put("path_first", sharedFirst);
        Put("path_last", sharedLast);
        await RequireSame();
        await RequireSame();

        Put("path_last", LastSource);
        Put(
            "path_first",
            OnLoad(
                FirstSource.Replace("parse_transform/2", "parse_transform/2,ready/0", StringComparison.Ordinal) + "\nready() -> ok.",
                "try ?MODULE:ready() of _ -> failed catch error:undef -> ok end"
            )
        );
        await RequireSame();

        Put(
            "path_first",
            """
            -module(path_first).
            -export([parse_transform/2]).
            parse_transform(F, O) ->
                Parent = self(),
                spawn(fun() -> Parent ! {first, path_helper:rewrite(F,O)} end),
                R = path_helper:rewrite(F,O),
                receive {first,R} -> R after 2000 -> error(timeout) end.
            """
        );
        Put("path_helper", OnLoad(HelperSource, "receive after 50 -> ok end"));
        await RequireSame();

        Put("path_first", OnLoad(FirstSource, "{error,deadlock}=code:ensure_loaded(?MODULE),ok"));
        Put("path_helper", HelperSource);
        await RequireSame();

        Put(
            "path_first",
            FirstSource.Replace("parse_transform/2", "parse_transform/2,ready/0", StringComparison.Ordinal)
            + "\nready() -> ok."
        );
        Put("path_helper", OnLoad(HelperSource, "path_first:ready()"));
        await RequireSame();

        Put("path_first", FirstSource);
        Put(
            "path_helper",
            OnLoad(
                HelperSource,
                """
            Parent = self(),
            spawn(fun() -> Parent ! {reply,code:ensure_loaded(?MODULE)} end),
            receive {reply,_} -> failed after 100 -> ok end
            """
            )
        );
        await RequireSame();

        Put("path_helper", HelperSource);
        Put(
            "path_first",
            FirstSource.Replace(
                "path_helper:rewrite",
                """
            {error,badfile} = code:load_binary(path_helper, "bad", <<1,2>>),
            {module,path_helper} = code:ensure_loaded(path_helper),
            {module,path_helper} = code:load_file(path_helper),
            {error,not_purged} = code:load_file(path_helper),
            path_helper:rewrite
            """,
                StringComparison.Ordinal
            )
        );
        await RequireSame();

        foreach (bool fail in new[] { false, true })
        {
            string next = HelperSource.Replace("rewrite/2", "rewrite/2,version/0", StringComparison.Ordinal)
                + "\nversion() -> new.";
            byte[] version = CodeGeneration.CompileBeamModule(fail ? OnLoad(next, "failed") : next, "path_helper.erl");
            string result = fail ? "{error,on_load_failure}" : "{module,path_helper}";
            string visible = fail ? "old" : "new";
            string original = HelperSource.Replace("rewrite/2", "rewrite/2,version/0,change/0", StringComparison.Ordinal);
            Put(
                "path_helper",
                original + $$"""

                version() -> old.
                change() ->
                    {{result}} = code:load_binary(?MODULE, "next.beam", <<{{string.Join(",", version)}}>>),
                    old = version(),
                    {{visible}} = ?MODULE:version().
                """
            );
            Put(
                "path_first",
                FirstSource.Replace("path_helper:rewrite", "path_helper:change(),path_helper:rewrite", StringComparison.Ordinal)
            );
            await RequireSame();
        }

        Put("path_helper", HelperSource);
        const string dynamicSource = """
            -module(path_first).
            -export([parse_transform/2]).
            parse_transform(Forms, Opts) ->
                M = case Forms of [] -> missing; _ -> path_helper end,
                M:rewrite(Forms, Opts).
            """;
        Put("path_first", dynamicSource);
        Put("path_last", LastSource);
        Put("path_boot", "-module(path_boot). -export([ready/0]). ready() -> ok.");
        Put("path_helper", HelperSource);
        await RequireSame();

        Put("path_helper", OnLoad(HelperSource, "path_boot:ready()"));
        await RequireSame();
        Put("path_first", OnLoad(FirstSource, "path_boot:ready()"));
        await RequireSame();

        // A syntactically referenced module in an untaken branch cannot
        // reject compilation, even when its initializer fails.
        Put(
            "path_first",
            FirstSource.Replace(
                "path_helper:rewrite(Forms, Opts)",
                "case Forms of [] -> unused:rewrite(Forms, Opts); _ -> path_helper:rewrite(Forms, Opts) end",
                StringComparison.Ordinal
            )
        );
        Put("unused", OnLoad("-module(unused). -export([rewrite/2]). rewrite(F,_) -> F.", "failed"));
        await RequireSame();

        Put("path_first", dynamicSource);
        foreach (string failure in new[] { "failed", "erlang:error(rejected)" })
        {
            Put("path_helper", OnLoad(HelperSource, failure));
            try
            {
                await RequireSame();
            }
            catch (NotSupportedException error) when (error.InnerException is ErlangException exception
                && exception.Reason.Equals(Term.A(ErlangErrorReasons.UndefinedFunction)))
            {
                continue;
            }

            throw new InvalidOperationException(PathFailure);
        }

        // The same compiler session can retry a failed provider, and then
        // a failed dynamic import, without retaining either failed image.
        await using var host = new BeamTransformCodePath([folder], cancellation);
        Term input = Term.String("retry");

        Task<Term> Invoke() => host.Invoke("path_first", input, Nil.Value)
            ?? throw new InvalidOperationException(PathFailure);

        Put("path_first", OnLoad(dynamicSource, "failed"));
        bool rejected = false;
        try
        {
            _ = await Invoke();
        }
        catch (CompileException)
        {
            rejected = true;
        }

        if (!rejected)
        {
            throw new InvalidOperationException(PathFailure);
        }

        Put("path_first", OnLoad(dynamicSource, "ok"));
        try
        {
            _ = await Invoke();
        }
        catch (NotSupportedException error) when (error.InnerException is ErlangException exception
            && exception.Reason.Equals(Term.A(ErlangErrorReasons.UndefinedFunction)))
        {
            Put("path_helper", OnLoad(HelperSource, "ok"));
            if ((await Invoke()).Equals(input))
            {
                return;
            }
        }

        throw new InvalidOperationException(PathFailure);
    }

    internal static async Task Run()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await CheckCodePath(deadline.Token);
        Term forms = ReadSubjectForms();
        byte[] transformer = CodeGeneration.CompileBeamModule(TransformerSource, Transformer + ".erl");
        byte[] firstPeer = CodeGeneration.CompileBeamModule(PeerSource, Peer + ".erl");
        string laterSource = PeerSource.Replace("first", "second", StringComparison.Ordinal);
        byte[] secondPeer = CodeGeneration.CompileBeamModule(laterSource, Peer + ".erl");
        var first = new RuntimeLibrarySelection(
        [
            RuntimeModuleSelection.Managed("erlang"),
            RuntimeModuleSelection.Beam(Transformer, transformer, [Peer, "erlang"]),
            RuntimeModuleSelection.Beam(Peer, firstPeer)
        ]);
        var second = new RuntimeLibrarySelection(
        [
            RuntimeModuleSelection.Managed("erlang"),
            RuntimeModuleSelection.Beam(Transformer, transformer, [Peer, "erlang"]),
            RuntimeModuleSelection.Beam(Peer, secondPeer)
        ]);

        Term value = Term.I(17);
        Term options = Term.List(Term.Tuple(Term.A(Option), value));
        Term annotatedPosition = Term.Tuple(Term.I(2), Term.I(4));

        Term Expected(string backend) => new Cons(
            Term.Tuple(
                Term.A("attribute"),
                annotatedPosition,
                Term.A(Marker),
                Term.Tuple(Term.A(backend), value)
            ),
            forms
        );
        if (!(await Invoke(first, options, deadline.Token)).Equals(Expected("first"))
            || !(await Invoke(second, options, deadline.Token)).Equals(Expected("second")))
        {
            throw new InvalidOperationException(WrongForm);
        }

        try
        {
            await Invoke(first, Nil.Value, deadline.Token);
            throw new InvalidOperationException(MissingError);
        }
        catch (ErlangException error) when (
            error.ExceptionClass == ErlangExceptionClasses.Throw
            && error.Reason.Equals(Term.A(MissingOption))
            && error.StackTraceTerm is Cons
        )
        {
        }

        var incomplete = new RuntimeLibrarySelection(
        [
            RuntimeModuleSelection.Managed("erlang"),
            RuntimeModuleSelection.Beam(Transformer, transformer, ["erlang"])
        ]);
        try
        {
            await Invoke(incomplete, options, deadline.Token);
            throw new InvalidOperationException(MissingDependency);
        }
        catch (InvalidOperationException error) when (
            error.Message == StartupFailure + Transformer
            && error.InnerException is NotSupportedException { Message: UnsupportedImport }
        )
        {
        }

        await VerifyDirectEmission(deadline.Token);

        Task<Term> Invoke(RuntimeLibrarySelection selection, Term transformOptions, CancellationToken cancellation) =>
            BeamParseTransformRunner.InvokeAsync(
                selection,
                Transformer,
                forms,
                transformOptions,
                RuntimeNativePrimitives.None,
                cancellation
            );
    }

    private static async Task VerifyDirectEmission(CancellationToken cancellation)
    {
        const string name = "direct_transform_subject";
        const string source = """
            -module(direct_transform_subject).
            -compile({parse_transform,beam_fixture_transform}).
            -export([value/0]).
            value() -> 1.
            """;
        const string rewrite = """
            -module(beam_fixture_transform).
            -export([parse_transform/2]).
            parse_transform([{function,F,value,0,[{clause,C,[],[],[{integer,I,1}]}]}|T], []) ->
                [{function,F,value,0,[{clause,C,[],[],[{integer,I,42}]}]}|T];
            parse_transform(Forms, [reject]) -> [{attribute,1,extra,true}|Forms];
            parse_transform([{attribute,_,compile,{parse_transform,_}}|_], []) -> erlang:error(unclean_transform);
            parse_transform([H|T], Options) -> [H|parse_transform(T, Options)];
            parse_transform([], _) -> [].
            """;
        var directory = Directory.CreateTempSubdirectory("erlang-direct-transform-");
        try
        {
            string path = Path.Combine(directory.FullName, name + ".erl");
            File.WriteAllText(path, source + "\n");
            var profile = new BeamReleaseBuildProfile(
                "10.0.4",
                path,
                directory.FullName,
                [],
                [],
                EmitDocumentation: false
            );
            byte[] transformer = CodeGeneration.CompileBeamModule(rewrite, Transformer + ".erl");
            var selection = new RuntimeLibrarySelection([
                RuntimeModuleSelection.Managed("erlang"),
                RuntimeModuleSelection.Beam(Transformer, transformer, ["erlang"])
            ]);
            byte[] actual = await CodeGeneration.CompileBeamFileWithParseTransformAsync(
                path,
                profile,
                selection,
                Transformer,
                Nil.Value,
                RuntimeNativePrimitives.None,
                cancellation: cancellation
            );
            await using var host = await ProcessRuntime.CreateAsync(selection, RuntimeNativePrimitives.None, cancellation);
            var image = host.Modules.SourceOwner(Transformer, "parse_transform", 2) as PreparedBeamImage
                ?? throw new InvalidOperationException("The host did not publish the selected transform image.");
            byte[] hosted = await CodeGeneration.CompileBeamFileWithPreparedParseTransformAsync(
                path,
                profile,
                host,
                image,
                Nil.Value,
                cancellation: cancellation
            );
            if (!hosted.AsSpan().SequenceEqual(actual))
                throw new InvalidOperationException("The prepared host and fresh selection must emit the same BEAM.");
            using var unpublished = host.Modules.PrepareBeam(transformer, new BeamDependencySelection(["erlang"]));
            try
            {
                _ = await CodeGeneration.CompileBeamFileWithPreparedParseTransformAsync(
                    path,
                    profile,
                    host,
                    unpublished,
                    Nil.Value,
                    cancellation: cancellation
                );
                throw new InvalidOperationException("An unpublished replacement transform was accepted.");
            }
            catch (InvalidOperationException error) when (error.Message == CodeGenerationDiagnostics.ParseTransformRequiresBeam(Transformer))
            {
            }
            try
            {
                _ = await CodeGeneration.CompileBeamFileWithParseTransformAsync(
                    path,
                    profile,
                    selection,
                    Transformer,
                    Term.List(Term.A("reject")),
                    RuntimeNativePrimitives.None,
                    cancellation: cancellation
                );
                throw new InvalidOperationException("Expected unsupported form changes to be rejected.");
            }
            catch (NotSupportedException error) when (error.Message.Contains("annotation-preserving", StringComparison.Ordinal))
            {
            }
            // Compare executable instructions against independent direct emission
            // of the rewritten source, not only the debug chunk.
            byte[] expected = CodeGeneration.CompileBeamModule(
                "-module(direct_transform_subject).\n-export([value/0]).\nvalue() -> 42.\n",
                name + ".erl"
            );
            byte[] old = CodeGeneration.CompileBeamModule(
                "-module(direct_transform_subject).\n-export([value/0]).\nvalue() -> 1.\n",
                name + ".erl"
            );

            byte[] Code(byte[] image) => Chunks(image).Single(section => section.Id == "Code").Data;
            if (!Code(actual).AsSpan().SequenceEqual(Code(expected))
                || Code(actual).AsSpan().SequenceEqual(Code(old)))
            {
                throw new InvalidOperationException("Expected the direct executable code to return the transformed literal.");
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Term ReadSubjectForms()
    {
        const string source = """
            -module(beam_transform_subject).
            -export([value/0]).
            value() -> ok.
            """;
        var directory = Directory.CreateTempSubdirectory("erlang-compilation-transform-");
        try
        {
            string path = Path.Combine(directory.FullName, Subject + ".erl");
            File.WriteAllText(path, source + "\n");
            var profile = new BeamReleaseBuildProfile(
                "10.0.10",
                path,
                directory.FullName,
                [],
                [],
                EmitDocumentation: false
            );
            byte[] image = CodeGeneration.CompileBeamFile(path, buildProfile: profile);
            byte[] debug = Chunks(image).Single(section => section.Id == "Dbgi").Data;
            if (ExternalTermFormat.Decode(RawEtf(debug)) is TupleTerm
                {
                    Items: [Atom { Name: "debug_info_v1" }, Atom { Name: "erl_abstract_code" },
                        TupleTerm { Items: [var forms, _] }]
                })
            {
                return forms;
            }

            throw new InvalidOperationException(WrongForm);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
