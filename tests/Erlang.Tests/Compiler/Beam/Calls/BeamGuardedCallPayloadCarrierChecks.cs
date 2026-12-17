namespace Erlang.Tests;

internal static class BeamGuardedCallPayloadCarrierChecks
{
    internal const string TestName = "compiler/beam/keeps-a-dead-guarded-call-payload-in-x";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_guarded_call_payload_carrier).
            -export([probe/0, consume/2, keep/2, reject/2]).

            consume({ok,V},X) when is_integer(V), V > 0 -> finish(V,X);
            consume(_,X) -> {no,X}.
            keep({ok,V}=T,X) when is_integer(V), V > 0 -> {finish(V,X),V,T};
            keep(T,X) -> {T,X}.
            reject({ok,V},X) when V =:= X -> finish(X,V);
            reject(T,_) -> T.
            finish(A,B) -> {A,B}.

            probe() ->
                {4,x} = consume({ok,4},x), {no,x} = consume({ok,0},x),
                {no,x} = consume({ok,1.0},x), {{4,x},4,{ok,4}} = keep({ok,4},x),
                {v,v} = reject({ok,v},v), {ok,1.0} = reject({ok,1.0},1),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_guarded_call_payload_carrier",
            source,
            "00c7679042e1a582fd6710feb570853fc0b744adc6f6bdd3bbdc4e9035904f73"
        );
    }
}
