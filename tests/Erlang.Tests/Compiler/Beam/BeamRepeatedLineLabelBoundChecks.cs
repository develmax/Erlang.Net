namespace Erlang.Tests;

internal static class BeamRepeatedLineLabelBoundChecks
{
    internal const string TestName = "compiler/beam/removes-repeated-lines-with-rewritten-label-count";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_repeated_line_label_bound).
            -export([probe/0, branch/2, protected/1]).

            branch(true, X) -> V = id(X), id(V);
            branch(false, X) -> id(X), element(1,X).
            protected(X) ->
                try id(X), element(2,X)
                catch error:badarg -> {bad,X}
                end.
            id(V) -> V.

            probe() ->
                a = branch(true,a), a = branch(false,{a}),
                {'EXIT',{badarg,_}} = (catch branch(false,no)),
                b = protected({a,b}), {bad,other} = protected(other),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_repeated_line_label_bound",
            source,
            "8e4612c218de35a3fe7c140c9b46b3483295078c66e87cbcd2bd9a5387941bc8"
        );
    }
}
