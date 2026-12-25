#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Output]) ->
    true = register(otp_option_parent, self()),
    Targets = [[fun erlang:node/0], [node(),fun erlang:node/0],
               [erlang,node,[]], [node(),erlang,node,[]]],
    Invalid = [[bad],[{min_heap_size,-1}],[{priority,bad}],[{max_heap_size,1}]],
    Rows = [capture(spawn_opt, T ++ [O]) || T <- Targets, O <- Invalid] ++
        [capture(F,[erlang,node,[],10,O]) || F <- [start,start_link,start_monitor],
         O <- Invalid ++ [bad,[monitor],[{monitor,[]}],[monitor,bad]]],
    io:format("~p rows~n",[length(Rows)]),
    ok = file:write_file(Output,term_to_binary(Rows)).
capture(F,A) ->
    try apply(proc_lib,F,A) of
        Result -> error({unexpected,Result})
    catch error:badarg:Stack ->
        Frames = lists:takewhile(fun({M,_,_,_}) -> M =/= ?MODULE end,Stack),
        [_|_] = Frames,
        [F,A,Frames]
    end.
