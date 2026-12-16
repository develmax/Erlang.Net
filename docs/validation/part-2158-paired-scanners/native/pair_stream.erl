-module(pair_stream).
-export([walk/1,unproven/1]).
walk(stop) -> [];
walk(P) ->
    {Head,Rest}=next(P),
    [Head|walk(Rest)].
next({K,V}) -> {K,V};
next(Key) -> {Key,stop}.
unproven(stop) -> [];
unproven(P) ->
    {Head,Rest}=get(P),
    [Head|unproven(Rest)].
