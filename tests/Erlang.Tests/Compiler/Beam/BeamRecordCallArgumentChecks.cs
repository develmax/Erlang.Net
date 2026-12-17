namespace Erlang.Tests;

internal static class BeamRecordCallArgumentChecks
{
    internal const string TestName = "compiler/beam/forwards-record-update-into-outgoing-call-argument";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_record_call_argument).
            -export([probe/0, forward/2, keep/2, element_arg/2, tail/2]).

            -record(state,{flag=open,payload}).
            forward(T,X) -> use(T#state{flag=closed},X).
            keep(T,X) -> {use(T#state{flag=closed},X),T}.
            element_arg(T,X) -> use(T#state.payload,[X,T]).
            tail(#state{flag=open}=T,X) -> use([T#state{flag=closed}],X);
            tail(T,X) -> {other,T,X}.
            use(A,B) -> {A,B}.

            probe() ->
                T = #state{payload=v}, C = T#state{flag=closed},
                {C,x} = forward(T,x), {{C,x},T} = keep(T,x),
                {v,[x,T]} = element_arg(T,x), {[C],x} = tail(T,x), {other,C,x} = tail(C,x),
                {'EXIT',{{badrecord,no},_}} = (catch forward(no,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_record_call_argument",
            source,
            "bbcc939d4b53cbcef9012f594f5088293327a314e097667cead837f3727e3707"
        );
    }
}
