namespace Erlang.Tests;

internal static class BeamSunkTupleArgumentFieldChecks
{
    internal const string TestName = "compiler/beam/sinks-dead-tuple-fields-to-owned-call-arguments";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_sunk_tuple_argument_field).
            -export([probe/0, sink/2, change/2, reuse/2]).

            sink({tag,A,B}, X) -> V = id(X), use(V,B,A).
            change({tag,A,_}, X) -> {tag,C,D} = id(X), use(A,D,C).
            reuse({tag,A,B}=R, X) -> V = id(X), {use(V,B,A),R}.
            id(X) -> X.
            use(A,B,C) -> {A,B,C}.

            probe() ->
                R = {tag,a,b}, {x,b,a} = sink(R,x),
                {a,d,c} = change(R,{tag,c,d}), {{x,b,a},R} = reuse(R,x),
                {'EXIT',{{badmatch,bad},_}} = (catch change(R,bad)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_sunk_tuple_argument_field",
            source,
            "0ff08cf36f1cba6dbb803c82255f232156188a7e40673ae3125149a65d494f6a"
        );
    }
}
