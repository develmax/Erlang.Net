#!/usr/bin/env escript
main([]) ->
    T = ets:new(index_host420, [public, set]),
    Rows = fun(A, B) -> [{I,I} || I <- lists:seq(A,B)] end,
    Extent = fun Count(I) ->
        case ets:slot(T, I) of
            '$end_of_table' -> I;
            _ -> Count(I + 1)
        end
    end,
    true = ets:insert(T, Rows(0,259)),
    Before = Extent(0),
    true = ets:safe_fixtable(T, true),
    true = ets:insert(T, Rows(260,299)),
    Fixed = Extent(0),
    true = lists:all(fun({K,_}=R) -> [R] =:= ets:lookup(T,K) end, Rows(0,299)),
    true = ets:safe_fixtable(T, false),
    Released = Extent(0),
    true = ets:insert(T, {0,0}),
    Replaced = Extent(0),
    Growth = [begin true = ets:insert(T, {I,I}), Extent(0) end || I <- lists:seq(300,310)],
    io:format("~p~n", [{Before,Fixed,Released,Replaced,Growth}]).
