#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

main([Native, Actual]) ->
    Original = load(Native),
    Replay = load(Actual),
    192 = length(Original),
    Pairs = lists:zip(Original, Replay),
    true = lists:all(fun({{K,_},{K,_}}) -> true; (_) -> false end, Pairs),
    Differences = [{Key, Previous, Resumed} ||
         {{Key,{Before,Asleep,Previous}}, {Key,{Before,Asleep,Resumed}}} <- Pairs,
         Previous =/= Resumed],
    48 = length([ok || {A,B} <- Pairs, A =/= B]),
    48 = length(Differences),
    48 = length([ok || {{erlang,later,_,_,_,_,_},_,_} <- Differences]),
    io:format("matched=144 different=48 entry=erlang:hibernate/3 delivery=later phase=resumed~n").

load(File) ->
    {ok, Bytes} = file:read_file(File),
    binary_to_term(Bytes).
