namespace Erlang.Tests;

internal static class BeamRetainedConstructorAliasChecks
{
    internal const string TestName = "compiler/beam/uses-available-x-in-constructor-with-retained-spill";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retained_constructor_alias).
            -export([probe/0, retained/2, arithmetic/2, projection/2]).

            retained(A,B) -> T = {A,B}, R = id(T), {R,A,T}.
            arithmetic(A,B) -> L = [A+1,B], R = id(L), {L,R,A}.
            projection({tag,A,B}=T,P) -> Q = [A,P], V = id(Q), {V,T,Q,B}.
            id(X) -> X.

            probe() ->
                T = {a,b}, {T,a,T} = retained(a,b), {[4,b],[4,b],3} = arithmetic(3,b),
                {[a,p],{tag,a,b},[a,p],b} = projection({tag,a,b},p),
                {'EXIT',{badarith,_}} = (catch arithmetic(no,b)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retained_constructor_alias",
            source,
            "47f84a5640fdfdd73b8e2275594b87f7ef5fd31ccc9f141dd08816c18269c234"
        );
    }
}
