namespace Erlang.Tests;

internal static class BeamNestedCheckedCallRootsChecks
{
    internal const string TestName = "compiler/beam/keeps-raw-checked-call-payload-before-destructive-projections";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_nested_checked_call_roots).
            -export([probe/0, nested/1, save/1, other/2]).

            nested(X) ->
                {ok,Payload} = id(X), {tag,V} = Payload, finish(V).
            save(X) ->
                {ok,Payload} = id(X), {tag,V} = Payload, {finish(V),Payload,X}.
            other(X, P) ->
                case id(X) of {ok,{tag,V}} -> finish(V); {ok,T} -> {T,P}; T -> {other,T} end.
            id(X) -> X.
            finish(V) -> {done,V}.

            probe() ->
                X = {ok,{tag,v}}, {done,v} = nested(X), {{done,v},{tag,v},X} = save(X),
                {'EXIT',{{badmatch,oops},_}} = (catch nested(oops)),
                {'EXIT',{{badmatch,p},_}} = (catch nested({ok,p})),
                {wrong,p} = other({ok,wrong},p), {other,bad} = other(bad,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_nested_checked_call_roots",
            source,
            "77001e1b8fc5d8fbc78206d494a4f9165d56187f0b899a2f96d38abde5947fa7"
        );
    }
}
