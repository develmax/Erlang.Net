namespace Erlang.Tests;

internal static class BeamCheckedTupleLiteralScratchChecks
{
    internal const string TestName = "compiler/beam/reuses-scratch-across-checked-tuple-literals";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_tuple_literal_scratch).
            -export([probe/0, checked/1, live/2]).

            checked({outer,field,ok,V}) -> {success,V};
            checked({outer,field,no,V}) -> {failure,V};
            checked(_) -> miss.
            live({outer,field,ok,V}=T, Extra) -> {T,[V,Extra]};
            live(T, Extra) -> {Extra,T}.

            probe() ->
                {success,x} = checked({outer,field,ok,x}),
                {failure,y} = checked({outer,field,no,y}),
                miss = checked({outer,bad,ok,z}), miss = checked({outer,field,unknown,z}),
                T = {outer,field,ok,a}, {T,[a,b]} = live(T,b), {b,other} = live(other,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_tuple_literal_scratch",
            source,
            "fced54d39b3c1209d6e7ab42084b1da0e41f205ad30ea80b0644fea6f88a1165"
        );
    }
}
