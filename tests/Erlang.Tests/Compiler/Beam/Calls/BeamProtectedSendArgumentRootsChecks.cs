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
            "a49261bd00ffa6c94d599ef604ec4f89a5f5707baba504a75a5553215f572a2c"
        );
    }
}
