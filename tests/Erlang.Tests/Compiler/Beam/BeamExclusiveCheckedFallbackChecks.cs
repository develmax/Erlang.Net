using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamExclusiveCheckedFallbackChecks
{
    internal const string TestName = "compiler/beam/shares-checked-tuple-projection-on-exclusive-fallback";
    private const string Name = "checked_fallback_probe";
    private const string Source = """
        -module(checked_fallback_probe).
        -export([route/1, run/0]).

        route(Input) ->
            case Input of
                {ok, {prompt,"login: "}, Saved} ->
                    {login,Saved};
                {ok, [{prompt,First},{prompt,Second}], _} ->
                    {prompts,First,Second};
                Other ->
                    {unmatched,Other}
            end.

        run() ->
            {login, data} = route({ok,{prompt,"login: "},data}),
            {prompts, first, second} = route({ok,[{prompt,first},{prompt,second}],data}),
            {unmatched, invalid} = route(invalid),
            {unmatched, {ok, short}} = route({ok,short}),
            {unmatched, {no, [{prompt,first},{prompt,second}], data}} =
                route({no,[{prompt,first},{prompt,second}],data}),
            {unmatched, {ok, wrong, data}} = route({ok,wrong,data}),
            ok.
        """;

    private enum Variant
    {
        Ordinary,
        ThirdEdge,
        Fallthrough,
        Aliased,
        DifferentField,
        Protected,
        Receive,
        Debug,
        Heap,
        DifferentInput
    }

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_exclusive_checked_fallback).
            -export([probe/0, chosen/1, share/2]).

            chosen({ok,{tag,A},Saved}) when is_atom(A) -> {atom,A,Saved};
            chosen({ok,{tag,A},Saved}) -> {other,A,Saved};
            chosen({ok,{tag,A,B},Saved}) -> {pair,A,B,Saved};
            chosen(X) -> {bad,X}.
            share({ok,{tag,A},_},A) -> same;
            share({ok,T,S},_) -> {T,S};
            share(X,_) -> X.

            probe() ->
                {atom,a,t} = chosen({ok,{tag,a},t}),
                {other,1,t} = chosen({ok,{tag,1},t}),
                {pair,a,b,t} = chosen({ok,{tag,a,b},t}),
                {bad,error} = chosen(error),
                same = share({ok,{tag,a},t},a),
                {{tag,a},t} = share({ok,{tag,a},t},b),
                {bad,t} = share({ok,bad,t},a),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_exclusive_checked_fallback",
            source,
            "8a39fab18b2dcb369c8ff00c4fd5cdb14db5cd09f7087837b41c63ecb85426fd"
        );
    }

    private static async Task CheckExistingCases()
    {
        byte[] sourceImage = CodeGeneration.CompileBeamModule(Source, Name + ".erl");
        var module = BeamModule.Prepare(sourceImage, new BeamDependencySelection([]));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            if (!Term.A("ok").Equals(await module.Invoke(context, "run")))
            {
                throw new InvalidOperationException(BeamExclusiveCheckedFallbackDiagnostics.Source);
            }

            return Nil.Value;
        });
    }

}
