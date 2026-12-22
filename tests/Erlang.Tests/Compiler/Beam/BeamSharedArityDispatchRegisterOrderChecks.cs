namespace Erlang.Tests;

internal static class BeamSharedArityDispatchRegisterOrderChecks
{
    internal const string TestName = "compiler/beam/orders-registers-in-exclusive-arity-selection-arms";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_shared_arity_dispatch_register_order).
            -export([probe/0, pick/2, wide/3]).

            pick({first,P}, X) -> {P,X};
            pick({second,P}, X) -> {id(X),[P]};
            pick({third,P,Q}, X) -> {Q,id(P),X};
            pick(T, X) -> {other,T,X}.
            wide({first,P}=T,X,Y) -> join(P,X,Y,T);
            wide(T,X,Y) -> join(Y,X,T,none).
            join(A,B,C,D) -> {A,B,C,D}.
            id(X) -> X.

            probe() ->
                {a,x} = pick({first,a},x), {x,[b]} = pick({second,b},x),
                {c,b,x} = pick({third,b,c},x), {other,{third,b},x} = pick({third,b},x),
                {p,x,y,{first,p}} = wide({first,p},x,y), {y,x,no,none} = wide(no,x,y),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_arity_dispatch_register_order",
            source,
            "403a26d34e862c08d9e7cfb56749b2369ccb89ded22f75282e311d0397ab8480"
        );
    }
}
