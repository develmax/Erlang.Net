#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    P = spawn(fun() -> receive stop -> ok end end),
    [begin
        M = lists:duplicate(N, hi),
        {reductions, Start} = process_info(self(), reductions),
        {reductions, A} = process_info(self(), reductions),
        P ! M,
        {reductions, B} = process_info(self(), reductions),
        erlang:send(P, M),
        {reductions, C} = process_info(self(), reductions),
        Sample = A - Start,
        io:format("~p ~p ~p~n", [N, B-A-Sample, C-B-Sample])
    end || N <- [0,30,31,32,33,62,63,64,65,95,96,97,1000]],
    P ! stop.
