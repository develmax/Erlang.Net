namespace Erlang.Tests;

internal static class BeamFrameValueLivenessChecks
{
    internal const string TestName = "compiler/beam/saves-source-values-used-after-register-clobbers";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_frame_value_liveness).
            -export([probe/0, live/4, dead/1, slots/3, branch/4]).

            live(A,B,C,_D) ->
                V = atom_to_list(A),
                W = list_to_atom(V ++ B),
                {V,W,C}.
            dead(A) -> atom_to_list(A).
            slots(X,Y,Z) ->
                A = list_to_atom(X),
                B = atom_to_list(Y),
                {A,list_to_atom(B ++ Z)}.
            branch(B,X,Y,Z) ->
                R = case B of
                    true -> {atom_to_list(X),Y};
                    false -> {list_to_atom(Y),X}
                end,
                {R,atom_to_list(Z)}.

            probe() ->
                {"ok",ok_now,tag} = live(ok,"_now",tag,discarded),
                "done" = dead(done),
                {a,bc} = slots("a",b,"c"),
                {{"a","b"},"c"} = branch(true,a,"b",c),
                {{b,a},"c"} = branch(false,a,"b",c),
                {'EXIT',{badarg,_}} = catch branch(true,42,"b",c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_frame_value_liveness",
            source,
            "f011a959242e68932902388fb5f0629d110bf7e87f991dc1928cce27e298033f"
        );
    }
}
