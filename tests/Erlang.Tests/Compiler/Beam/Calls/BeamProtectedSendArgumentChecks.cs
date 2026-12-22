namespace Erlang.Tests;

internal static class BeamProtectedSendArgumentChecks
{
    internal const string TestName = "compiler/beam/builds-protected-message-tuple-in-outgoing-x1";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_protected_send_argument).
            -export([probe/0, send/2, keep/2, direct/2]).

            send(To,V) -> try To ! {value,V} catch error:badarg -> {invalid,To} end.
            keep(To,V) ->
                M = {value,V},
                try To ! M, {sent,M,V} catch error:badarg -> {failed,M,To} end.
            direct(To,V) -> To ! {direct,V}.

            probe() ->
                {value,first} = send(self(),first), receive {value,first} -> ok after 0 -> error(missing) end,
                {sent,{value,x},x} = keep(self(),x), receive {value,x} -> ok after 0 -> error(missing) end,
                {invalid,42} = send(42,bad), {failed,{value,v},42} = keep(42,v),
                {direct,v} = direct(self(),v), receive {direct,v} -> ok after 0 -> error(missing) end,
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_protected_send_argument",
            source,
            "64cad88cee638ad539e06ef001be70e04be94d0b7e05b428e76590a561143c9c"
        );
    }
}
