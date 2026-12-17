namespace Erlang.Tests;

internal static class BeamProtectedSendArgumentRootsChecks
{
    internal const string TestName = "compiler/beam/clears-saved-roots-before-closed-protected-send";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_protected_send_argument_roots).
            -export([probe/0, deliver/3, handler/3]).

            deliver(To,V,Key) ->
                Payload = build(V,Key),
                try To ! Payload catch error:badarg -> failed end.
            handler(To,V,Key) ->
                Payload = build(V,Key),
                try To ! Payload catch error:badarg -> {failed,V,Key,Payload} end.
            build(V,K) -> {K,V}.

            probe() ->
                {k,v} = deliver(self(),v,k), receive {k,v} -> ok after 0 -> error(missing) end,
                failed = deliver(123,v,k), {failed,v,k,{k,v}} = handler(123,v,k),
                {j,p} = handler(self(),p,j), receive {j,p} -> ok after 0 -> error(missing) end,
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_protected_send_argument_roots",
            source,
            "90f9ef019b0a10930b90a6aa9661d43df2091a37f48c01293e7670c5e54b54ad"
        );
    }
}
