namespace Erlang.Tests;

internal static class BeamSharedArityPayloadRetryChecks
{
    internal const string TestName = "compiler/beam/reuses-a-shared-arity-payload-on-list-retry";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_shared_arity_payload_retry).
            -export([probe/0, retry/1, changed/2]).

            retry({first,[H|T]}) -> {H,T};
            retry({second,[]}) -> empty;
            retry({third,[H|_]}) -> H;
            retry({_,L}) when is_list(L) -> {list,L};
            retry(T) -> {other,T}.
            changed({_,P}, X) -> {P,retry(id(X))}.
            id(X) -> X.

            probe() ->
                {a,[b]} = retry({first,[a,b]}), empty = retry({second,[]}),
                v = retry({third,[v]}), {list,[]} = retry({first,[]}),
                {other,{third,no}} = retry({third,no}), {other,x} = retry(x),
                {p,q} = changed({first,p},{third,[q]}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_arity_payload_retry",
            source,
            "2ac999162c1d206465ef280c537485156b9929d0eb8db64bad50591ade0ca97a"
        );
    }
}
