#!/usr/bin/env escript
%%! +S 4:4
-mode(compile).

main([R,D]) ->
    N = list_to_integer(R),
    Depth = list_to_integer(D),
    [begin
        [trial(I,Q,Depth) || I <- lists:seq(0,N-1)],
        io:format("verified ~w ~w ~w ~w~n",[Q,N,Depth,N*2])
    end || Q <- [on_heap,off_heap]].

payload(I) -> << <<((X+I) rem 251)>> || X <- lists:seq(0,4095) >>.

trial(I,Q,D) ->
    Phase = I rem 3,
    Owner = self(),
    {R,RR} = spawn_monitor(fun() ->
        process_flag(message_queue_data,Q),
        Owner ! {ready,self()},
        receive {mark,S} ->
            {message_queue_len,D} = process_info(self(),message_queue_len),
            true = erlang:garbage_collect(),
            S ! armed
        after 60000 -> error(mark) end,
        receive drain -> true = Phase /= 2 after 60000 -> error(drain) end,
        true = erlang:garbage_collect(),
        B = payload(I),
        [receive {J,B} -> ok; Other -> error({bad_message,J,Other})
         after 60000 -> error({missing,J}) end || J <- lists:seq(0,2*D-1)],
        {message_queue_len,0} = process_info(self(),message_queue_len)
    end),
    receive {ready,R} -> ok after 60000 -> error(ready) end,
    {S,SR} = spawn_monitor(fun() ->
        B = payload(I),
        [R ! {J,B} || J <- lists:seq(0,D-1)],
        R ! {mark,self()},
        receive armed -> ok after 60000 -> error(armed) end,
        Owner ! {release,self()},
        [R ! {J,B} || J <- lists:seq(D,2*D-1)],
        case Phase of 1 -> R ! drain; _ -> ok end
    end),
    receive {release,S} -> ok after 60000 -> error(release) end,
    case Phase of 2 -> exit(R,kill); _ -> ok end,
    down(S,SR,normal),
    case Phase of 0 -> R ! drain; _ -> ok end,
    down(R,RR,case Phase of 2 -> killed; _ -> normal end),
    receive {'DOWN',_,_,_,_} -> error(extra_down) after 0 -> ok end.

down(P,Ref,Expected) ->
    receive {'DOWN',Ref,process,P,Reason} -> Expected = Reason
    after 60000 -> error({missing_down,P}) end,
    false = demonitor(Ref,[info]).
