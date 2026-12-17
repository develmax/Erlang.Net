-module(guarded_fun).
-export([split/1,tag/1,validate/1,public/3,bins/2]).
split(V) -> route(fun(X) -> lists:reverse(X) end, fun(Y) -> lists:sort(Y) end,V).
route(F,_G,L) when is_list(L) -> F(L);
route(F,G,{A,B}) -> lists:append([F(A)|G(B)]).
tag(Value) ->
    High=fun({N,_}) -> N+1 end,
    Low=fun(T) -> {other,T} end,
    choose(Value,High,Low).
choose({N,_}=Pair,F,_G) when N >= 12 -> {high,F(Pair)};
choose(Pair,_F,G) -> {low,G(Pair)}.
validate(Items) ->
    Check=fun(N) when is_integer(N) -> yes; (_) -> no end,
    checked(size,42,Check,Items).
checked(Key,Default,F,Items) when is_list(Items) andalso is_function(F) ->
    V=lookup(Key,Items,Default),
    case F(V) of yes -> V; no -> exit({wrong,Key,V}) end.
lookup(Key,Items,Default) -> proplists:get_value(Key,Items,Default).
bins([{I,N}|T],[{{Lo,Hi},Total}|R]) when Lo=<I,I=<Hi ->
    bins(T,[{{Lo,Hi},Total+N}|R]);
bins(L=[{I,_N}|_],[H={{_Lo,Hi},_Total}|R]) when I>Hi ->
    [H|bins(L,R)];
bins([I|T],Buckets) when is_integer(I) ->
    bins([{I,1}|T],Buckets);
bins([],Buckets) -> Buckets.
public(F,_G,L) when is_list(L) -> F(L);
public(F,G,{A,B}) -> lists:append([F(A)|G(B)]).
