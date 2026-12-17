namespace Erlang.Tests;

internal static class BeamTerminalConstructorArgumentTrimChecks
{
    internal const string TestName = "compiler/beam/trims-a-consumed-terminal-constructor-argument-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_constructor_argument_trim).
            -export([probe/0, tail/2, retained/2, other/3, external/2]).

            tail({A,B}, T) -> X = id(A), finish([X,B|T]).
            retained({A,B}=R, T) -> X = id(A), {finish([X,B|T]),R,X}.
            other({A,B}, T, Mode) ->
                X = id(B),
                case Mode of yes -> finish([A,X|T]); no -> {X,B,A,T} end.
            external({A,B}, T) -> X = id(A), length([X,B|T]).
            id(X) -> X.
            finish(L) -> {result,L}.

            probe() ->
                T = {a,b}, {result,[a,b|t]} = tail(T,t),
                {{result,[a,b|t]},T,a} = retained(T,t),
                {result,[a,b|t]} = other(T,t,yes), {b,b,a,t} = other(T,t,no),
                3 = external(T,[c]), {'EXIT',{badarg,_}} = (catch external(T,bad)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_constructor_argument_trim",
            source,
            "5abafe89991440673baaac7db6101a1ae38c7b4e5af06bab2e307a23ad559e08"
        );
    }
}
