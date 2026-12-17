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
                "fd8d0be0989b1ab1c3bc2b661b9727f80d5268896e238148783dbb7c48c259de"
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
                "28ab2c6de975e3d75bed7aebcfac07fb7f5cd00dbed795c70ff1985de86a0936"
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
                "8f79ad59450275002d74568ea4a318571d188ee7078b4cbe9649e3f13f482f5d"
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
                "f91ef94390d975fd64ca4da6b74461e1ab55870a8750848cf5b1a3e2cdaa1307"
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
                "4d36da5d03f738647bb00194b09106c38b27740e3e0278c29ff91ff9a6b566f1"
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
                "c8e9e95d23460f512cd962e5df3a83c25988067b7d3fff5e218e8855a055991b"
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
