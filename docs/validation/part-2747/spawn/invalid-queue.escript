#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1:1 +SDio 1
-mode(compile).
main([]) ->
    F = fun() -> ok end,
    On = {message_queue_data,on_heap},
    Off = {message_queue_data,off_heap},
    Bad = {message_queue_data,1},
    io:format("~s~n",[erlang:system_info(system_version)]),
    lists:foreach(fun(Opts) ->
        try erlang:spawn_opt(F,Opts) of
            Success -> erlang:error({unexpected,Success})
        catch
            error:badarg:Stack ->
                [{erlang,spawn_opt,[F,Opts],Info}|_] = Stack,
                io:format("~0p ~0p~n",[Opts,Info])
        end
    end, [[Bad],[{message_queue_data,invalid},Off],[On,Bad],[On|1]]).
