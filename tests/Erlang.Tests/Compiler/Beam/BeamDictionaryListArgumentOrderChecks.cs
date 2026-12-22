namespace Erlang.Tests;

internal static class BeamDictionaryListArgumentOrderChecks
{
    internal const string TestName = "compiler/beam/orders-constant-arguments-after-dictionary-list-producers";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_dictionary_list_argument_order).
            -export([probe/0, args/1, narrow/1, depends/1, side/1]).

            args(X) -> collect(first,second,[X,get(key)]).
            narrow(X) -> collect(a,b,[get(key)|X]).
            depends(X) -> V = get(key), collect(V,X,[V,X]).
            side(X) -> Old = get(key), put(key,X), collect(Old,get(key),[X,Old]).
            collect(A,B,C) -> {A,B,C}.

            probe() ->
                put(key,k), {first,second,[x,k]} = args(x), {a,b,[k|t]} = narrow(t),
                {k,x,[k,x]} = depends(x), {k,y,[y,k]} = side(y), y = erase(key),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_dictionary_list_argument_order",
            source,
            "1fc0cc3b54926bd5de13d3898910647e8ca4a7ad8e9b482323099293f3b4d3af"
        );
    }
}
