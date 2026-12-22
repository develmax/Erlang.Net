namespace Erlang.Tests;

internal static class BeamCheckedRetryArityCarrierChecks
{
    internal const string TestName = "compiler/beam/reuses-dead-entry-tuple-register-across-arity-retry";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_retry_arity_carrier).
            -export([probe/0, retry/1, live/1]).

            retry({wrapper,{tag,A}}) -> A;
            retry({wrapper,{tag,A,B}}) -> {A,B};
            retry(_) -> no.
            live({wrapper,{tag,A}}=T) -> {A,T};
            live({wrapper,{tag,A,B}}=T) -> {B,A,T};
            live(T) -> {reject,T}.

            probe() ->
                x = retry({wrapper,{tag,x}}), {x,y} = retry({wrapper,{tag,x,y}}),
                no = retry({wrapper,{bad,x}}), no = retry(atom),
                T = {wrapper,{tag,a}}, {a,T} = live(T), U = {wrapper,{tag,b,c}},
                {c,b,U} = live(U), {reject,{wrapper,z}} = live({wrapper,z}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_retry_arity_carrier",
            source,
            "9356f761f21f7354cb2ee008bc272f545408f0ab04549a33cb393c3080b99923"
        );
    }
}
