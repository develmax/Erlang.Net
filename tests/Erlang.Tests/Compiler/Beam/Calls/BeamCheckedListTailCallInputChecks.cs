namespace Erlang.Tests;

internal static class BeamCheckedListTailCallInputChecks
{
    internal const string TestName = "compiler/beam/keeps-a-checked-list-tail-in-its-outgoing-argument";

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckBoundProvenance();
    }

    private static async Task CheckBoundProvenance()
    {
        const string source = """
            -module(beam_checked_list_tail_call_input_bound).
            -export([probe/0, start/2, unknown/1, escape/0, mixed/1]).

            start(A,B) -> closed(A-1,B+1,[]).
            closed(A,B,[_|R]) -> closed(A,B,R);
            closed(A,B,[]) when A < B -> {lt,A,B};
            closed(A,B,[]) -> {ge,A,B}.
            unknown(Value) -> open(Value,Value,[]).
            escape() -> fun open/3.
            mixed(Value) -> open(Value-1,Value+1,[]).
            open(A,B,[_|R]) -> open(A,B,R);
            open(A,B,[]) when A < B -> {lt,A,B};
            open(A,B,[]) -> {ge,A,B}.

            probe() ->
                {lt,1,3} = start(2,2),
                {ge,3,2} = start(4,1),
                {ge,x,x} = unknown(x),
                {lt,1.5,3.5} = mixed(2.5),
                F = escape(), {lt,1,x} = F(1,x,[again]),
                {'EXIT',{badarith,_}} = catch start(x,0),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_list_tail_call_input_bound",
            source,
            "87ea529a007f86e69b85dd2bbb8aa005d980dca5e7742c8c12ea5bc820e8b9a6"
        );
    }

    private static async Task CheckExistingCases()
    {
        const string original = """
            -module(closed_arithmetic_bounds).
            -export([start/2]).
            start(Low, High) -> loop(Low - 1, High + 1, []).
            loop(Low, High, [_ | Rest]) -> loop(Low, High, Rest);
            loop(Low, High, []) -> {Low, High}.
            """;
        const string file = "closed_arithmetic_bounds.erl";
        BeamCompilerOracle.CompileAndCompare(original, file);
        BeamCompilerOracle.CompileAndCompare(original + "\nunknown(Value) -> loop(Value, Value, []).", file);
        BeamCompilerOracle.CompileAndCompare(original + "\nescape() -> fun loop/3.", file);

        const string source = """
            -module(beam_checked_list_tail_call_input).
            -export([probe/0, call/2, keep/2, changed/2]).

            call([H|T], X) -> V = id(H), finish(T,V,X);
            call([], X) -> {empty,X}.
            keep([H|T]=L, X) -> V = id(H), finish(T,V,{X,L}).
            changed([H|T], X) -> V = id(H), finish(X,T,V).
            id(X) -> X.
            finish(A,B,C) -> {A,B,C}.

            probe() ->
                {[b],a,x} = call([a,b],x), {empty,x} = call([],x),
                {t,h,{x,[h|t]}} = keep([h|t],x), {x,t,h} = changed([h|t],x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_list_tail_call_input",
            source,
            "83464e34e21dc7ecebc8a9abec9207ddddd00aa7a6efb29b7b26f7b4d0a25adb"
        );
    }
}
