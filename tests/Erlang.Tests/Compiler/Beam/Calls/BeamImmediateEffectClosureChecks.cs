namespace Erlang.Tests;

internal static class BeamImmediateEffectClosureChecks
{
    internal const string TestName = "compiler/beam/inlines-isolated-immediate-effect-closures";
    private const string Source = """
        -module(immediate_effect_closures).
        -export([direct/1,collision/1,returned/1,indirect/1]).
        direct(Input) ->
            fun() -> Local = Input, retain(Local) end(),
            kept.
        collision(Outer) ->
            fun() -> Outer = 1, retain(Outer) end(),
            kept.
        returned(Input) ->
            fun() -> retain(Input) end.
        indirect(Input) ->
            F = fun() -> retain(Input) end,
            F(),
            kept.
        siblings(Input) ->
            fun() -> V = case get(x) of undefined -> a; Seen -> Seen end, retain({Input,V}) end(),
            fun() -> V = case get(x) of undefined -> b; Seen -> Seen end, retain({Input,V}) end(),
            kept.
        repeated(V) ->
            fun() -> V = a, retain(V) end(),
            fun() -> V = b, retain(V) end(),
            V.
        retain(X) -> put(value, X).
        """;

    internal static async Task Run()
    {
        BeamCompilerOracle.CompileAndCompare(Source, "immediate_effect_closures.erl");
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_immediate_effect_closure).
            -export([probe/0, direct/1,collision/1,returned/1,indirect/1,siblings/1,repeated/1]).

            direct(Input) ->
                fun() -> Local = Input, retain(Local) end(),
                kept.
            collision(Outer) ->
                fun() -> Outer = 1, retain(Outer) end(),
                kept.
            returned(Input) ->
                fun() -> retain(Input) end.
            indirect(Input) ->
                F = fun() -> retain(Input) end,
                F(),
                kept.
            siblings(Input) ->
                fun() -> V = case get(x) of undefined -> a; Seen -> Seen end, retain({Input,V}) end(),
                fun() -> V = case get(x) of undefined -> b; Seen -> Seen end, retain({Input,V}) end(),
                kept.
            repeated(V) ->
                fun() -> V = a, retain(V) end(),
                fun() -> V = b, retain(V) end(),
                V.
            retain(X) -> put(value, X).

            probe() ->
                kept = direct(saved),
                saved = get(value),
                kept = collision(1),
                1 = get(value),
                {'EXIT',{{badmatch,1},_}} = catch collision(2),
                F = returned(held),
                1 = get(value),
                1 = F(),
                held = get(value),
                kept = indirect(later),
                later = get(value),
                kept = siblings(arg),
                {arg,b} = get(value),
                undefined = put(x,different),
                kept = siblings(arg),
                {arg,different} = get(value),
                {'EXIT',{{badmatch,b},_}} = catch repeated(a),
                a = get(value),
                erase(value),
                erase(x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_immediate_effect_closure",
            source,
            "174defb91b856a86aa841b72ae6a0667f5f3e6bc30ede61ea23ecb2a3eafb6aa"
        );
    }
}
