#!/usr/bin/env escript
%%! +S 4:4
-mode(compile).

main([R,D]) ->
    Rounds = list_to_integer(R),
    Depth = list_to_integer(D),
    [begin
        Counts = [trial(I,Q,Depth) || I <- lists:seq(0,Rounds-1)],
        io:format("verified ~w ~w ~w ~w ~w~n",[Q,Rounds,Depth,Rounds*3,lists:sum(Counts)])
    end || Q <- [on_heap,off_heap]].

payload(I) -> << <<((X+I) rem 251)>> || X <- lists:seq(0,4095) >>.

trial(I,Q,D) ->
    Phase = I rem 3,
    Owner = self(),
    {S,SR} = spawn_monitor(fun() ->
        receive {go,R} ->
            B = payload(I),
            [R ! {J,B} || J <- lists:seq(0,D-1)],
            R ! mark,
            receive armed -> ok after 60000 -> error(armed) end,
            Cut = minimum(Phase,D),
            [R ! {J,B} || J <- lists:seq(D,Cut-1)],
            Owner ! {cut,self()},
            case Phase of
                0 -> ok;
                _ -> [R ! {J,B} || J <- lists:seq(Cut,2*D-1)]
            end,
            receive after 60000 -> error(missed_kill) end
        after 60000 -> error(go) end
    end),
    {R,RR} = spawn_monitor(fun() ->
        process_flag(message_queue_data,Q),
        Ref = monitor(process,S),
        S ! {go,self()},
        receive mark -> ok after 60000 -> error(mark) end,
        {message_queue_len,D} = process_info(self(),message_queue_len),
        true = erlang:garbage_collect(),
        S ! armed,
        down(S,Ref,killed),
        {message_queue_len,N} = process_info(self(),message_queue_len),
        true = N >= minimum(Phase,D) andalso N =< maximum(Phase,D),
        true = erlang:garbage_collect(),
        B = payload(I),
        [receive {J,B} -> ok; Other -> error({bad_message,J,Other})
         after 60000 -> error({missing,J}) end || J <- lists:seq(0,N-1)],
        {message_queue_len,0} = process_info(self(),message_queue_len),
        Owner ! {drained,self(),N}
    end),
    receive {cut,S} -> ok after 60000 -> error(cut) end,
    true = exit(S,kill),
    down(S,SR,killed),
    Count = receive {drained,R,C} -> C after 60000 -> error(drain) end,
    down(R,RR,normal),
    receive Unexpected -> error({unexpected,Unexpected}) after 0 -> Count end.

minimum(2,D) -> D + D div 2;
minimum(_,D) -> D.
maximum(0,D) -> D;
maximum(_,D) -> 2*D.

down(P,Ref,Expected) ->
    receive {'DOWN',Ref,process,P,Reason} -> Expected = Reason
    after 60000 -> error({missing_down,P}) end,
    false = demonitor(Ref,[info]).
