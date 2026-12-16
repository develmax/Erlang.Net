-module(argument_slots).
-export([single/1,pair/1,receiver/1,forward/1,relay/1,rewrite/1,tuple/1,atom/1,point/1,choose/1,constant/1,field/1]).
single(L) -> lists:filter(fun({hidden,_})->false;(_)->true end,L).
pair(M) -> maps:map(fun(first,_)->zero;(_,V)->V end,M).
receiver(M) -> proxy:send(fun(first,_)->zero;(_,V)->V end,M).
forward(L) -> proxy:send(fun({hidden,_})->false;(_)->true end,L).
relay(M) -> proxy:send(fun(first)->zero;(V)->V end,M).
rewrite(M) -> proxy:send(fun(first,V)->setelement(2,V,zero);(_,V)->V end,M).
tuple(L) -> proxy:send(fun({a,_})->zero;(V)->V end,L).
atom(L) -> proxy:send(fun(first)->false;(_)->true end,L).
point(L) -> proxy:send(fun(first,_)->false;(_,_)->true end,L).
choose(L) -> proxy:send(fun({a,_},_)->zero;(_,V)->V end,L).
constant(L) -> proxy:send(fun(_)->true end,L).
field(L) -> proxy:send(fun("x")->zero;(V)->V end,L).
