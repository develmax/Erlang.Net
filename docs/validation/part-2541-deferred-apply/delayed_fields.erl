-module(delayed_fields).
-export([run/4,open/2]).
-record(ctx,{pair,other,log}).
run(Suffix,P,V,L) -> invoke(Suffix,#ctx{pair=P,other=V,log=L}).
invoke(Suffix,#ctx{pair={A,B},other=V,log=L}) ->
    Prefix="lis" ++ Suffix,
    Target=list_to_atom(Prefix),
    Path=Prefix ++ ".dat",
    lists:append(L,lists:reverse(Path)),
    lists:reverse(L),
    Target:reverse([{a,A},{b,B},{v,V}]).
open(Suffix,#ctx{pair={A,B},other=V,log=L}) ->
    Prefix="lis" ++ Suffix,
    Target=list_to_atom(Prefix),
    Path=Prefix ++ ".dat",
    lists:append(L,lists:reverse(Path)),
    lists:reverse(L),
    Target:reverse([{a,A},{b,B},{v,V}]).
