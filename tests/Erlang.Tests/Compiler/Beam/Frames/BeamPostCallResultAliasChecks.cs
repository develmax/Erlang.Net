namespace Erlang.Tests;

internal static class BeamPostCallResultAliasChecks
{
    internal const string TestName = "compiler/beam/retains-the-sole-postcall-result-in-x0";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_post_call_result_alias).
            -export([probe/0, result/1, closure/1, overwritten/2, ignored/1]).

            result(X) -> V = id(X), use(V).
            closure(X) -> V = id(X), fun() -> V end.
            overwritten(X,P) -> V = id(X), Y = id(P), {use(V),Y}.
            ignored(X) -> _ = touch(X), use(other).
            id(X) -> {record_tag,X}.
            touch(X) -> put(arg,X).
            use(V) -> {copy,V}.

            probe() ->
                {copy,{record_tag,a}} = result(a), F = closure(v), {record_tag,v} = F(),
                {{copy,{record_tag,x}},{record_tag,p}} = overwritten(x,p),
                {copy,other} = ignored(a), a = erase(arg),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_post_call_result_alias",
            source,
            "838fda78cbcdb7394ea95db962a9af148b9219eb8006fe81f284f7592b7546ec"
        );
    }
}
