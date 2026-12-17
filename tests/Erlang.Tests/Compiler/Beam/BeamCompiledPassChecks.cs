using System.Security.Cryptography;
using Erlang;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamCompiledPassChecks
{
    internal const string TestName = "compiler/beam/compiled-otp-passes";
    private const string WrongResult = "Execution of the release compiler fixture differs from OTP.";
    private const string WorkingDirectory = "c:/compiler/example";

    private const string BranchSource = """
        -module(branch_pipeline).
        -export([read/1,guard/2,step/1]).
        read(Input) ->
            case step(Input) of
                {ok,N} when is_integer(N), N >= 0 -> {ok,N+1};
                {ok,_} -> invalid;
                error -> missing
            end.
        guard(A, B) ->
            X = case A of
                    {x, U} when is_integer(U) -> U;
                    {y, U} when is_integer(U) -> U;
                    _ -> 0
                end,
            try ?MODULE:step(B) of
                {ok, V} -> {X, V};
                error -> X
            catch error:badarg -> {X, failed}
            end.
        step({ok,N}) -> {ok,N};
        step(fail) -> erlang:error(badarg);
        step(_) -> error.
        """;

    private const string FoldSource = """
        -module(fold_pipeline).
        -export([scale/1,mask/1,dynamic/1,invalid/1,compare/0]).
        scale(N) -> N * math:pow(2.0, -53).
        mask(N) -> (N + 3) rem round(math:pow(2, 32)).
        dynamic(Exponent) -> math:pow(2, Exponent).
        invalid(N) -> N + math:pow(-1, 0.5).
        compare() -> {'\x{10000}' > '\x{e000}', 0.0 =:= -0.0, 1 =:= 1.0}.
        """;

    private const string InlineSource = """
        -module(inline_pipeline).
        -export([run/2]).
        run(A,B) ->
            F = fun(X) -> plus(X, B) end,
            {F(A), F(B), plus(A, 5)}.
        plus(A, B) when is_integer(A) -> A + B;
        plus(_, _) -> no.
        """;

    private const string QuotedSource = """
        -module(quoted_pipeline).
        -compile({parse_transform,merl_transform}).
        -export([literal/0,guard/0,call/1]).
        literal() -> merl:quote("ok").
        guard() -> merl:quote(17, "(X) when is_atom(X) -> {tag, X}").
        call(Text) -> merl:quote(Text).
        """;

    internal static async Task Run()
    {
        // Hashes come from compile:forms/2 on the pinned Windows OTP. Check
        // instructions independently of the platform's ETF compression.
        BeamModule branch = Compile(
            "branch_pipeline",
            BranchSource,
            [],
            "079CC4CC4ED65F36B53315CCBED7737117184376D3E88A05C2FC9998D8E6DAD6",
            "3C4A53DD782AD3F8B55EB8B48677F86B2C599570F47906C7F5DFA0B66113E3DE"
        );
        BeamModule fold = Compile(
            "fold_pipeline",
            FoldSource,
            [],
            "2BB9AE946416ED26546E57DF2CCB7613CF9DA50BE8DAEDB6D4310D4C81111AF5",
            "EF212A84B4351CA2C330D75CADC4446942AB2B64BA4A7EACA0B70ACE5003CBD2"
        );
        BeamModule quoted = Compile(
            "quoted_pipeline",
            QuotedSource,
            [],
            "886DE0DF15049CFCCDC7E1C07C771F8B13E73674E2421966032509B837DFDAEA",
            "45F9850DD82DFF41EC66ED95999BF941F1A36F57DF637F08F97BD3ADFF0F80C2"
        );

        // The two compilers see the same module and different inliner options.
        // Neither the flag table nor the process dictionary can cross a session.
        var concurrent = await Task.WhenAll(Task.Run(WithInlining), Task.Run(WithoutInlining));
        var repeated = WithInlining();

        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term ok = Term.A("ok");
            Term no = Term.A("no");
            if (!Term.Tuple(ok, Term.I(6)).Equals(await branch.Invoke(context, "read", Term.Tuple(ok, Term.I(5))))
                || !Term.A("invalid").Equals(await branch.Invoke(context, "read", Term.Tuple(ok, Term.I(-1))))
                || !Term.A("missing").Equals(await branch.Invoke(context, "read", no))
                || !new FloatTerm(1.0).Equals(await fold.Invoke(context, "scale", Term.I(1L << 53)))
                || !Term.I(4).Equals(await fold.Invoke(context, "mask", Term.I((1L << 32) + 1)))
                || !Term.Tuple(Term.A("true"), Term.A("false"), Term.A("false")).Equals(await fold.Invoke(context, "compare"))
                || !Term.Tuple(Term.A("atom"), Term.I(1), ok).Equals(await quoted.Invoke(context, "literal")))
            {
                throw new InvalidOperationException(WrongResult);
            }

            foreach (var module in concurrent.Append(repeated))
            {
                if (!Term.Tuple(Term.I(10), Term.I(12), Term.I(9)).Equals(await module.Invoke(
                    context,
                    "run",
                    Term.I(4),
                    Term.I(6)
                ))
                    || !Term.Tuple(no, Term.I(12), no).Equals(await module.Invoke(
                        context,
                        "run",
                        no,
                        Term.I(6)
                    )))
                {
                    throw new InvalidOperationException(WrongResult);
                }
            }

            return Nil.Value;
        });
    }

    private static BeamModule WithInlining() => Compile(
        "inline_pipeline",
        InlineSource,
        [Term.A("inline")],
        "4A4C7C05CF77FFC615C42FAB299A3EDA0BD7BA1404471E219784FF044FCD9D59",
        "846A3890B7AD39751A743339759E4252426B9C2DF330743A014FDA0DD9F31C22"
    );

    private static BeamModule WithoutInlining() => Compile(
        "inline_pipeline",
        InlineSource,
        [Term.A("inline"), Term.A("no_inline")],
        "BADF0464250390C7DB31537E5211E54A510A05C1ACB6EB996C8B2EDDEC78EC08",
        "C0D8CFCCD2D1AD84217F7431770FD54CEA7234AD1106808F77B0ECC874D343D1"
    );

    internal static BeamModule Compile(
        string module,
        string source,
        Term[] flags,
        string expectedCode,
        string expectedFile,
        params string[] dependencies
    )
    {
        var directory = Directory.CreateTempSubdirectory("erlang-compiled-passes-");
        try
        {
            string file = module + ".erl";
            string path = Path.Combine(directory.FullName, file);
            File.WriteAllText(path, source.ReplaceLineEndings("\n") + "\n");
            Term[] options = [Term.A("debug_info"), Term.A("no_docs"), .. flags, Term.A("no_spawn_compiler_process")];
            var profile = new BeamReleaseBuildProfile(
                "10.0.6",
                WorkingDirectory + "/" + file,
                WorkingDirectory,
                [],
                [],
                RecordedCompileOptions: options,
                RecordedDebugOptions: options,
                EmitDocumentation: false
            );
            byte[] image = CodeGeneration.CompileBeamFile(path, buildProfile: profile);
            byte[] code = BeamDocumentationEmissionChecks.Chunks(image).Single(chunk => chunk.Id == "Code").Data;
            RequireDigest(module, code, expectedCode);
            if (BeamOtpEtfCompression.HasPinnedCompressor)
            {
                RequireDigest(module, image, expectedFile);
            }

            return BeamModule.Prepare(image, new BeamDependencySelection(dependencies));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    internal static void RequireDigest(string module, byte[] bytes, string expected)
    {
        string actual = Convert.ToHexString(SHA256.HashData(bytes));
        if (actual != expected)
        {
            throw new InvalidOperationException(BeamCompiledPassDiagnostics.Digest(module, actual, expected));
        }
    }
}
