namespace Erlang.Tests;

internal static class BeamCheckedCatchArgumentChecks
{
    internal const string TestName = "compiler/beam/places-checked-tuple-call-arguments-before-the-catch-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_catch_argument).
            -export([probe/0, protected/2, observed/2, inside/2]).

            protected({ok,A,B},P) -> catch consume(B,A,P);
            protected(T,_) -> {invalid,T}.
            observed({ok,A,B}=T,P) -> {catch consume(B,A,P),T}.
            inside(T,P) -> catch begin {ok,A,B} = T, consume(B,A,P) end.
            consume(B,A,fail) -> throw({bad,B,A});
            consume(B,A,P) -> {B,A,P}.

            probe() ->
                T = {ok,a,b}, {b,a,p} = protected(T,p), {bad,b,a} = protected(T,fail),
                {invalid,no} = protected(no,p), {{bad,b,a},T} = observed(T,fail),
                {'EXIT',{{badmatch,no},_}} = inside(no,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_catch_argument",
            source,
            "454530f2e54d91260a4350389ea5307bc3e34259ed245915794dfe0d21757013"
        );
    }
}
