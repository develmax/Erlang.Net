-module(comparison_effect_probe).
-export([different/1,same/1,unknown/1,again/1,lookup/2,numeric/1]).
lookup(find,X) ->
    Rows = [{key,X}],
    Flag = false /= lists:keyfind(key,1,Rows),
    Flag orelse erlang:put(X,missing),
    {X,not Flag};
lookup(_,X) -> {X,skipped}.
numeric(X) ->
    Flag = 1 == erlang:get(X),
    Flag andalso erlang:put(X,number),
    {Flag,not Flag}.
different(X) ->
    Flag = absent /= erlang:get(X),
    Flag orelse erlang:put(X,changed),
    {true,not Flag}.
same(X) ->
    Flag = erlang:get(X) =:= 1,
    Flag andalso erlang:put(X,hit),
    {result,not Flag}.
unknown(X) ->
    Flag = erlang:get(X),
    Flag orelse erlang:put(X,changed),
    {true,not Flag}.
again(X) ->
    Flag = absent /= erlang:get(X),
    Flag orelse erlang:put(X,changed),
    {Flag,not Flag}.
