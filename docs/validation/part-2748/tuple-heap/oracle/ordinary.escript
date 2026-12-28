#!/usr/bin/env escript
-mode(compile).

main([Dir,Out,Profile]) ->
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    Image = filename:join(Dir,"tuple_heap"),
    {module,tuple_heap} = code:load_abs(Image),
    Groups = [initial,packed,snapshot,swept,filled,again,nested,repeat,shared,bad_first,bad_last,bad_tail,empty,automatic,dictionary,major,released,reclaimed,negative,bad_item,older,only,last_call,bad_only,bad_final],
    Groups = lists:filter(fun(F) -> erlang:function_exported(tuple_heap,F,2) end,Groups),
    Rows = [{F,N,test(F,N)} || F <- Groups, N <- sizes(Profile,F)],
    ok = file:write_file(Out,term_to_binary(Rows)),
    io:format("~B workers, ~B profiles~n",[length(Rows),length(Groups)]).

sizes(Profile,F) when F =:= only; F =:= last_call; F =:= bad_only; F =:= bad_final ->
    cases(Profile) ++ case Profile of
        "smoke" -> [2048,4096];
        "range" -> [1200,1345,1600,1720,1800,1930,2048,4096]
    end;
sizes(Profile,_) -> cases(Profile).

cases("smoke") -> [0,8,37,38,39,40,41,55,56,73,74,80,81,82,126,127,130,131,144,159,160,180,181,200,225,256,987,1024];
cases("range") -> lists:seq(0,256) ++ [300,350,375,450,512,610,800,987,1024].

test(F,N) ->
    {P,M} = spawn_opt(tuple_heap,F,[self(),N],[monitor,{min_heap_size,233}]),
    receive ready -> ok; {'DOWN',M,process,P,E} -> error({early,F,N,E}) after 12000 -> error(timeout) end,
    Info = wait(P,2000),
    P ! check,
    receive done -> ok; {'DOWN',M,process,P,E2} -> error({verify,F,N,E2}) after 12000 -> error(timeout) end,
    receive {'DOWN',M,process,P,normal} -> ok after 12000 -> error(timeout) end,
    Info.

wait(_,0) -> error(no_wait);
wait(P,N) ->
    case process_info(P,[status,heap_size,total_heap_size,stack_size]) of
        [{status,waiting},{heap_size,H},{total_heap_size,T},{stack_size,S}] -> {H,T,S};
        _ -> receive after 1 -> wait(P,N-1) end
    end.
