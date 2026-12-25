#!/usr/bin/env escript
-mode(compile).
main(_) ->
    [check(M) || M <- [erlang,proc_lib]].

check(M) ->
    Parent = self(),
    Wake = fun() ->
        {current_function,F} = process_info(self(),current_function),
        true = F =/= {erlang,hibernate,3},
        {current_location,L} = process_info(self(),current_location),
        true = L =/= {erlang,hibernate,3,[]},
        receive go -> Parent ! {awake,self()} after 2000 -> error(lost) end
    end,
    {P,R} = spawn_monitor(M,hibernate,[erlang,apply,[Wake,[]]]),
    wait(P,2000),
    Keys = [status,current_function,current_location,current_stacktrace,stack_size,message_queue_len],
    Snapshot = process_info(P,Keys),
    Default = process_info(P),
    [begin
        Item = process_info(P,K),
        Item = lists:keyfind(K,1,Snapshot),
        case lists:member(K,[status,current_function,stack_size,message_queue_len]) of
            true -> Item = lists:keyfind(K,1,Default);
            false -> ok
        end
    end || K <- Keys],
    io:format("~w ~w~n",[M,Snapshot]),
    P ! go,
    receive {awake,P} -> ok after 3000 -> error(wake) end,
    receive {'DOWN',R,process,P,normal} -> ok after 3000 -> error(exit) end.

wait(_,0) -> error(timeout);
wait(P,N) ->
    case process_info(P,status) of
        {status,waiting} -> ok;
        _ -> timer:sleep(1), wait(P,N-1)
    end.
