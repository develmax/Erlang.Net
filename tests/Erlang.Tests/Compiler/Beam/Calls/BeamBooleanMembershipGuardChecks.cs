namespace Erlang.Tests;

internal static class BeamBooleanMembershipGuardChecks
{
    internal const string TestName = "compiler/beam/coalesces-adjacent-exhaustive-boolean-guards";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_boolean_membership_guard).
            -export([probe/0, boolean/1, mixed/1, shared/2]).

            boolean(X) when X =:= true; X =:= false -> yes;
            boolean(_) -> no.
            mixed(X) when X =:= true; X =:= other -> yes;
            mixed(_) -> no.
            shared(X, Y) when X =:= true; X =:= false; Y =:= accept -> X;
            shared(_, _) -> no.

            probe() ->
                yes = boolean(true), yes = boolean(false), no = boolean(other), no = boolean(1),
                yes = mixed(true), yes = mixed(other), no = mixed(false),
                value = shared(value,accept), false = shared(false,any), no = shared(value,deny),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_boolean_membership_guard",
            source,
            "0318ba11349568de37c917ff07dcd3831565c8265c287fb34ad1ae2bb041122f"
        );
    }
}
