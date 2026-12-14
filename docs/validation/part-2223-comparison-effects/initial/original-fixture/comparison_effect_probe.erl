-module(comparison_effect_probe).
-export([different/1,same/1,unknown/1,again/1]).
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
