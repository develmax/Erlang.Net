namespace Erlang.Tests;

internal static class BeamRetainedNestedStatusChecks
{
    internal const string TestName = "compiler/beam/retains-original-status-before-a-nested-tag-dispatch";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retained_nested_status).
            -export([probe/0, nested/2, preserve/2]).

            nested(S, P) ->
                case id(S) of
                    {ok,{retry,V}} -> {V,P};
                    {ok,_} -> {bad,S};
                    {error,V} -> {error,V,P};
                    _ -> S
                end.
            preserve(S, P) -> {nested(S,P),S}.
            id(X) -> X.

            probe() ->
                {v,p} = nested({ok,{retry,v}},p), {bad,{ok,no}} = nested({ok,no},p),
                {error,e,p} = nested({error,e},p), other = nested(other,p),
                {{v,p},{ok,{retry,v}}} = preserve({ok,{retry,v}},p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retained_nested_status",
            source,
            "6d19c7dde68081de464c9237b63171d97f92f5285f79bae752292ae949b41852"
        );
    }
}
