namespace Erlang.Tests;

internal static class BeamFunctionClauseEntryFrameChecks
{
    internal const string TestName = "compiler/beam/delays-the-frame-before-own-function-clause-failure";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_function_clause_entry_frame).
            -export([probe/0, entry/2, mutating/2, guarded/2]).

            entry({tag,V},P) when is_integer(V) -> {id(V),P}.
            mutating(X,P) -> {tag,V} = id(X), {id(V),P}.
            guarded(T,P) when element(1,T) =:= tag -> {id(element(2,T)),P}.
            id(X) -> X.

            probe() ->
                {3,p} = entry({tag,3},p), {'EXIT',{function_clause,_}} = (catch entry({tag,a},p)),
                {'EXIT',{function_clause,_}} = (catch entry(no,p)),
                {'EXIT',{{badmatch,no},_}} = (catch mutating(no,p)),
                {'EXIT',{function_clause,_}} = (catch guarded(other,p)),
                {'EXIT',{badarg,_}} = (catch guarded({tag},p)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_function_clause_entry_frame",
            source,
            "1fd141fb0c499d8a3197ad683835290f9190b262b39fe431448daff8df15b320"
        );
    }
}
