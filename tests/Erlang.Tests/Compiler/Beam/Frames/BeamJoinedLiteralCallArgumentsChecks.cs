namespace Erlang.Tests;

internal static class BeamJoinedLiteralCallArgumentsChecks
{
    internal const string TestName = "compiler/beam/forwards-joined-literal-through-exclusive-call-arms";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_joined_literal_call_arguments).
            -export([probe/0, choose/2, retain/2, effect/2]).

            choose(Flag,X) ->
                V = case Flag of true -> first; false -> second end,
                case X of {ok,P} -> id({V,P}); _ -> id({none,V}) end.
            retain(Flag,X) ->
                V = case Flag of true -> first; false -> second end,
                {id({V,X}),V}.
            effect(Flag,X) ->
                V = case Flag of true -> a; false -> b end,
                put(choice,V), id(X-1).
            id(Y) -> Y.

            probe() ->
                {first,v} = choose(true,{ok,v}), {none,second} = choose(false,other),
                {{second,x},second} = retain(false,x), 4 = effect(true,5), a = get(choice),
                {'EXIT',{badarith,_}} = (catch effect(false,bad)), b = erase(choice),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_joined_literal_call_arguments",
            source,
            "323c551e3fb0a818a23fcc2384d71fb16d8d85abd65174fcad9b15d5001a9a9e"
        );
    }
}
