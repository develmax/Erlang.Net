#!/usr/bin/env escript
-mode(compile).
main([Root, Output]) ->
    "29.2.1" = string:trim(binary_to_list(element(2,
        file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"]))))),
    File = filename:join(Root,"hibernate_frames"),
    {module,hibernate_frames} = code:load_abs(File),
    {Pid, Mon} = hibernate_frames:apply_start(15000),
    receive ready -> ok after 4000 -> error(ready) end,
    {waiting,Before,11} = wait(Pid,1000),
    {module,hibernate_frames} = code:load_abs(File),
    Check = erlang:check_process_code(Pid,hibernate_frames),
    Purged = code:soft_purge(hibernate_frames),
    {waiting,After,11} = wait(Pid,1000),
    Pid ! wake,
    Wake = receive {heap_size,Size} -> Size after 4000 -> error(wake) end,
    Down = receive {'DOWN',Mon,process,Pid,Reason} -> Reason after 4000 -> error(down) end,
    Recorded = {passive,Before,Check,Purged,After,Wake,Down},
    {passive,11,false,true,11,17731,normal} = Recorded,
    ok = file:write_file(Output,term_to_binary(Recorded)),
    io:format("~w~n",[Recorded]).
wait(_,0) -> error(timeout);
wait(Pid,N) ->
    case process_info(Pid,[status,message_queue_len,current_function,heap_size,total_heap_size]) of
        [{status,waiting},{message_queue_len,0},{current_function,{erlang,hibernate,3}},
         {heap_size,H},{total_heap_size,T}] -> {waiting,H,T};
        _ -> receive after 1 -> wait(Pid,N-1) end
    end.
