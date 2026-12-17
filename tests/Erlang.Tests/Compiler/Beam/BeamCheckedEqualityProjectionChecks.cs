namespace Erlang.Tests;

internal static class BeamCheckedEqualityProjectionChecks
{
    internal const string TestName = "compiler/beam/reuses-the-checked-payload-across-an-equality-test";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_equality_projection).
            -export([probe/0, match/2, original/2]).

            match({tag,A,B}, P) when A =:= P -> {A,B};
            match({tag,_,B}, B) -> fallback;
            match(_,_) -> no.
            original({tag,A,B}=T, A) -> {T,B};
            original(T, P) -> {P,T}.

            probe() ->
                {1,b} = match({tag,1,b},1), fallback = match({tag,1,b},b),
                no = match({tag,1,b},1.0), no = match(no,b),
                {{tag,1,b},b} = original({tag,1,b},1), {a,{tag,1,b}} = original({tag,1,b},a),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_equality_projection",
            source,
            "2910ea425d3d3adbbd4355b63a149d0505521106d967f8857ad7700d914bfb06"
        );
    }
}
