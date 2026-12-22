using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamPassTransformChecks
{
    internal const string TestName = "compiler/beam/transform-export-dispatch-and-order";
    private const string NoFailure = "The compiler accepted an unavailable transform or function.";

    internal static Task Run()
    {
        // OTP-29.1.1 compile:file with binary and deterministic options.
        {
            const string source = """
                -module(core_selected).
                -compile({core_transform,cerl_inline}).
                -export([run/1]).
                run(X) -> tuple(X,X).
                tuple(A,B) -> {ok,A,B}.
                """;
            BeamOtpImageChecks.Require(
                CodeGeneration.CompileBeamModule(source + "\n", "core_selected.erl"),
                "dcee3a87196247addda8501dada7422a2906f27de78c8ec3e7fd5fa3cfee7021"
            );
        }

        {
            const string source = """
                -module(core_twice).
                -compile([{core_transform,cerl_inline},{core_transform,cerl_inline}]).
                -export([run/1]).
                run(X) -> pair(fun(A) -> {A, A} end, X).
                pair(F,X) -> F(X).
                """;
            BeamOtpImageChecks.Require(
                CodeGeneration.CompileBeamModule(source + "\n", "core_twice.erl"),
                "cb7fae13ff258ef68925871f7266d5d609e83627fdf8d802c0acf95e99063a74"
            );
        }

        {
            const string source = """
                -module(core_disabled).
                -compile([no_copt,{core_transform,missing_core_probe}]).
                -export([run/1]).
                run(X) -> X.
                """;
            BeamOtpImageChecks.Require(
                CodeGeneration.CompileBeamModule(source + "\n", "core_disabled.erl"),
                "a160bbb1bef207648085dc6df222b99be1c2c263898aed148f6c05ce47babec2"
            );
        }

        {
            const string source = """
                -module(core_missing).
                -compile({core_transform,missing_core_probe}).
                -export([run/1]).
                run(X) -> X.
                """;
            Reject(source + "\n", "core_missing.erl", "missing_core_probe");
        }

        {
            const string source = """
                -module(probe_merl).
                -compile({parse_transform,merl_transform}).
                -export([run/1]).
                run(X) -> {merl:quote("help"), merl:unknown(X)}.
                """;
            BeamOtpImageChecks.Require(
                CodeGeneration.CompileBeamModule(source + "\n", "probe_merl.erl"),
                "1736a1b983f5ec0e67778a0c5200eafe9f6f548bf95dedbd24b95c9829451ff5"
            );
        }

        {
            const string source = """
                -module(probe_merl_literal).
                -compile({parse_transform,merl_transform}).
                -export([run/1]).
                run(X) -> {merl:quote("foo"), merl:unknown(abc),X}.
                """;
            Reject(source + "\n", "probe_merl_literal.erl", "undef");
        }

        {
            const string source = """
                -module(probe_columns).
                -compile({parse_transform,ms_transform}).
                -export([run/1]).
                run(X) -> ets:fun2ms(fun({K,V}) when K > X -> V end).
                """;
            BeamOtpImageChecks.Require(
                CodeGeneration.CompileBeamModule(source + "\n", "probe_columns.erl"),
                "ceac1a0f9ad9449de3d7aca556a0b41d95ea7d7738f6e3558160e2b69e927c90"
            );
        }

        {
            const string source = """
                -module(probe_no_columns).
                -compile([{parse_transform,ms_transform},{error_location,line}]).
                -export([run/1]).
                run(X) -> ets:fun2ms(fun({K,V}) when K > X -> V end).
                """;
            BeamOtpImageChecks.Require(
                CodeGeneration.CompileBeamModule(source + "\n", "probe_no_columns.erl"),
                "31710053b2c65b114c4a49addd90334fb4109fc5827c3f14eca257ac01a38be7"
            );
        }

        return Task.CompletedTask;
    }

    private static void Reject(string source, string file, string reason)
    {
        try
        {
            CodeGeneration.CompileBeamModule(source, file);
        }
        catch (NotSupportedException error) when (error.Message.Contains(reason, StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidOperationException(NoFailure);
    }
}
