namespace Erlang.Tests;

internal static class BeamNestedTrySlotChecks
{
    internal const string TestName = "compiler/beam/reuses-inner-try-slots-with-an-active-outer-handler";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_nested_try_slot).
            -export([probe/0, nested/2, deep/3]).

            nested(A,B) ->
                try
                    X = element(1,A),
                    try {X,length(B)} catch error:badarg -> {inner,X} end
                catch error:badarg -> outer
                end.
            deep(A,B,C) ->
                try
                    X = element(1,A),
                    try
                        N = length(B),
                        try {X,N,hd(C)} catch error:badarg -> {third,X,N} end
                    catch error:badarg -> {second,X}
                    end
                catch error:badarg -> first
                end.

            probe() ->
                {x,1} = nested({x},[v]), {inner,x} = nested({x},no), outer = nested(no,[v]),
                {x,1,v} = deep({x},[a],[v]), {third,x,1} = deep({x},[a],[]),
                {second,x} = deep({x},bad,[a]), first = deep(bad,[a],[b]),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_nested_try_slot",
            source,
            "ca769c448769aa87d86971e732b00aea17a3a66f47c665a3985031c0a2d6df12"
        );
    }
}
