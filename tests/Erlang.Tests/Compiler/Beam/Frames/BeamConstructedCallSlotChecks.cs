namespace Erlang.Tests;

internal static class BeamConstructedCallSlotChecks
{
    internal const string TestName = "compiler/beam/clears-dead-constructed-call-slots";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_constructed_call_slot).
            -export([probe/0, call/2, branch/3, protected/2, list/2]).

            call(A,B) -> V = id(A), use({tag,[V,B]}).
            branch(A,B,true) -> V = id(A), {use({tag,[V,B]}),A};
            branch(A,B,false) -> {A,B}.
            protected(A,B) ->
                V = id(A),
                try use({tag,[V,B]}) catch throw:_ -> {old,A,B,V} end.
            list(A,B) -> V = id(A), use([V,B]).
            use({tag,[raise,_]}) -> throw(reason);
            use(X) -> X.
            id(X) -> X.

            probe() ->
                {tag,[a,b]} = call(a,b), {{tag,[a,b]},a} = branch(a,b,true),
                {a,b} = branch(a,b,false), {old,raise,b,raise} = protected(raise,b), [a,b] = list(a,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_constructed_call_slot",
            source,
            "1f24b4af8b476bce5b45eb2007bc1941a2a81c9eec767b4a6e9b514ca5ce6eb4"
        );
    }
}
