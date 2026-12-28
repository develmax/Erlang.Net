#!/usr/bin/env escript
-mode(compile).
main([Root, Output]) ->
    "29.2.1" = string:trim(binary_to_list(element(2,
        file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"]))))),
    {module,hibernate_frames} = code:load_abs(filename:join(Root,"hibernate_frames")),
    Rows = [check(Shape) || Shape <- [minimal,tail,last,dynamic,held,deep,data,both,raised,233,377,987,15000]],
    ok = file:write_file(Output,term_to_binary(Rows)),
    io:format("~w~n",[Rows]).

check(Shape) ->
    {Pid, Mon} = case Shape of
        raised -> hibernate_frames:raise_start();
        N when is_integer(N) -> hibernate_frames:apply_start(Shape);
        _ -> hibernate_frames:start(Shape)
    end,
    case Shape of
        held -> receive hold -> Pid ! start after 4000 -> error(hold) end;
        _ -> receive ready -> ok after 4000 -> error(ready) end
    end,
    {F,S,H,T,U} = before_wake(Pid,1000),
    true = garbage_collect(Pid),
    {F,S,H,T,U} = before_wake(Pid,1000),
    Pid ! wake,
    Answer = receive
        done when is_atom(Shape) -> done;
        {heap_size,Size} when is_integer(Shape),Size >= Shape -> Size
    after 4000 -> error({wake,Shape})
    end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 4000 -> error(down) end,
    io:format("~w ~w~n",[Shape,{F,S,H,T,U,Answer}]),
    {Shape,F,S,H,T,U,Answer}.

before_wake(_,0) -> error(timeout);
before_wake(Pid,N) ->
    Keys = [status,message_queue_len,current_function,stack_size,heap_size,total_heap_size,garbage_collection_info],
    case process_info(Pid, Keys) of
        [{status,waiting},{message_queue_len,0},{current_function,F},{stack_size,S},
         {heap_size,H},{total_heap_size,T},{garbage_collection_info,G}] ->
            H = proplists:get_value(heap_block_size,G),
            S = proplists:get_value(stack_size,G),
            {F,S,H,T,proplists:get_value(heap_size,G)};
        _ -> receive after 1 -> before_wake(Pid,N-1) end
    end.
