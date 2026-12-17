using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamManagedTransformChecks
{
    internal const string TestName = "compiler/beam/transformed-forms-drive-both-backends";
    private const string Mismatch = "The C# and BEAM backends must implement the transformed functions.";
    private const string UnexpectedEpp = "The source string parser must not expand macros when a transform is selected.";

    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);

        Task Check(
            string module,
            string function,
            Term[] arguments,
            Term expected
        ) => actor.InvokeAsync(async context =>
        {
            Term actual = await runtime.Modules.Call(
                context,
                module,
                function,
                arguments
            );
            if (!actual.Equals(expected))
            {
                throw new InvalidOperationException($"{Mismatch} {module}:{function} returned {actual}, expected {expected}.");
            }

            return Nil.Value;
        });

        Term first = Term.A("$1");
        Term second = Term.A("$2");
        Term larger = Term.List(Term.Tuple(Term.A(">"), first, Term.Tuple(Term.A("const"), Term.I(5))));

        // OTP-29.1.1 compile:file/2 with [binary,deterministic], followed
        // by code:load_binary/3 and the calls below on the matching ERTS.
        {
            const string source = """
                -module(diam_probe).
                -compile({parse_transform,diameter_exprecs}).
                -export_records([rec]).
                -record(rec,{a=ok,b=7}).
                -export([create/0]).
                create()->#rec{}.
                """;
            const string name = "diam_probe";
            byte[] image = CodeGeneration.CompileBeamModule(source + "\n", name + ".erl");
            BeamOtpImageChecks.Require(image, "910d9a1d91f3be481d70cb4ac2da83e99396b33d44218a7671a413b7f82d28ce");
            new Parser(source).ParseModule().Register(runtime.Modules);
            await Check(
                name,
                "#new-rec",
                [],
                Term.Tuple(Term.A("rec"), Term.A("ok"), Term.I(7))
            );
            await Check(
                name,
                "#info-rec",
                [Term.A("fields")],
                Term.List(Term.A("a"), Term.A("b"))
            );
            await Check(
                name,
                "#get-rec",
                [Term.A("a"), Term.Tuple(Term.A("rec"), Term.I(5), Term.I(2))],
                Term.I(5)
            );
        }

        {
            const string source = """
                -module(ms_probe).
                -compile({parse_transform,ms_transform}).
                -export([run/1]).
                run(X) -> ets:fun2ms(fun({K,V}) when K > X -> V end).
                """;
            const string name = "ms_probe";
            byte[] image = CodeGeneration.CompileBeamModule(source + "\n", name + ".erl");
            BeamOtpImageChecks.Require(image, "9c2160a48b00d9ef0192a329a200fed6ab07c07416667527958964add71047c7");
            new Parser(source).ParseModule().Register(runtime.Modules);
            await Check(
                name,
                "run",
                [Term.I(5)],
                Term.List(Term.Tuple(Term.Tuple(first, second), larger, Term.List(second)))
            );
        }

        {
            const string source = """
                -module(eu_probe).
                -compile({parse_transform,eunit_autoexport}).
                left_test()->hello.
                right_test_()->ok.
                """;
            const string name = "eu_probe";
            byte[] image = CodeGeneration.CompileBeamModule(source + "\n", name + ".erl");
            BeamOtpImageChecks.Require(image, "c4d60fab15a1e96bf51d79e893c16ff61b3aae15a23f71f5744c96b3159a6f0d");
            new Parser(source).ParseModule().Register(runtime.Modules);
            await Check(
                name,
                "left_test",
                [],
                Term.A("hello")
            );
            await Check(
                name,
                "right_test_",
                [],
                Term.A("ok")
            );
        }

        {
            const string source = """
                -module(merl_probe).
                -compile({parse_transform,merl_transform}).
                -export([run/1]).
                run(X)->{merl:quote("foo"),X}.
                """;
            const string name = "merl_probe";
            byte[] image = CodeGeneration.CompileBeamModule(source + "\n", name + ".erl");
            BeamOtpImageChecks.Require(image, "ac757d6a30d6ba0b8a9dd98e58e9b8295c845a7f1bc8c168adf43e12515922a2");
            new Parser(source).ParseModule().Register(runtime.Modules);
            await Check(
                name,
                "run",
                [Term.I(5)],
                Term.Tuple(Term.Tuple(Term.A("atom"), Term.I(1), Term.A("foo")), Term.I(5))
            );
        }

        {
            const string source = """
                -module(plain_probe).
                -export([run/1]).
                run(X)->X+1.
                """;
            const string name = "plain_probe";
            byte[] image = CodeGeneration.CompileBeamModule(source + "\n", name + ".erl");
            BeamOtpImageChecks.Require(image, "d6732abb5b879ae806f164e754c3223e764c1f7e2a3867d1a991a38f49075d95");
            new Parser(source).ParseModule().Register(runtime.Modules);
            await Check(
                name,
                "run",
                [Term.I(5)],
                Term.I(6)
            );
        }

        {
            const string source = """
                -module(ms_many_probe).
                -compile([{parse_transform,ms_transform},{parse_transform,eunit_autoexport}]).
                select_test() -> ets:fun2ms(fun({K,V}) -> {V,K} end).
                """;
            const string name = "ms_many_probe";
            byte[] image = CodeGeneration.CompileBeamModule(source + "\n", name + ".erl");
            BeamOtpImageChecks.Require(image, "7e9c4ed1dabe41477725ad0af9bcd1fa95269ee012d34877a7949676e53d9785");
            new Parser(source).ParseModule().Register(runtime.Modules);
            await Check(
                name,
                "select_test",
                [],
                Term.List(Term.Tuple(Term.Tuple(first, second), Nil.Value, Term.List(Term.Tuple(Term.Tuple(second, first)))))
            );
        }

        {
            const string source = """
                -module(with_record_probe).
                -compile({parse_transform,ms_transform}).
                -record(r,{a,b}).
                -export([run/1]).
                run(N) -> ets:fun2ms(fun(#r{a=A,b=B}) when A > N -> {A,B} end).
                """;
            const string name = "with_record_probe";
            byte[] image = CodeGeneration.CompileBeamModule(source + "\n", name + ".erl");
            BeamOtpImageChecks.Require(image, "30ffcaab716529f014d695081113034bf1c22e5dac2b2991f18afee604a3e3e4");
            new Parser(source).ParseModule().Register(runtime.Modules);
            await Check(
                name,
                "run",
                [Term.I(5)],
                Term.List(Term.Tuple(Term.Tuple(Term.A("r"), first, second), larger, Term.List(Term.Tuple(Term.Tuple(first, second)))))
            );
        }

        string directory = Directory.CreateTempSubdirectory("managed-transform-").FullName;
        try
        {
            const string input = """
                -module(macro_transform).
                -compile({parse_transform,merl_transform}).
                -include("quote.hrl").
                -export([run/0]).
                run() -> merl:quote(?TEXT).
                """;
            string path = Path.Combine(directory, "macro_transform.erl");
            await File.WriteAllTextAsync(path, input);
            await File.WriteAllTextAsync(Path.Combine(directory, "quote.hrl"), "-define(TEXT, \"inserted_atom\").");
            string generated = CodeGeneration.CompileModuleFile(path);
            if (!generated.Contains("Term.A(\"inserted_atom\")", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(Mismatch);
            }

            try
            {
                CodeGeneration.CompileModule(input, path);
            }
            catch (CompileException)
            {
                return;
            }

            throw new InvalidOperationException(UnexpectedEpp);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
