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
            BeamOtpImageChecks.Require(image, "68e98953d6eff20a82937cb6c0850f15590551cf657a32d0520a6cc169bf1d4a");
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
            BeamOtpImageChecks.Require(image, "39622c5359612ff57de1bb266d8ac0b6a411af7290bb89849ec44f7ae8431c06");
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
            BeamOtpImageChecks.Require(image, "b2d582fd144d0d1912a0e185d4467148385c0fd2748aaf6849c0fbe60915f838");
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
            BeamOtpImageChecks.Require(image, "05f16f56c6873e655edc794250c6d5e5f916fc5f57ee7a860dfa8b3e8ab7804c");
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
            BeamOtpImageChecks.Require(image, "9ad3b34751e4d453b8ea53d379a199a11dc0a6fb3323e2a82dfc53dfee326e7c");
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
            BeamOtpImageChecks.Require(image, "3e3d53d86b3b4096a25d9ffb3719cbd1b273faa4f45ff975612e58b03cd303a7");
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
            BeamOtpImageChecks.Require(image, "f8713d1405d06d9741eab91c783737c8218675fb8424f74077dede115e2dbe14");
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
