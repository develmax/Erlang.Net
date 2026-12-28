#!/usr/bin/env escript
%%! +S 4:4
-mode(compile).

main([R,D]) ->
    Rounds = list_to_integer(R),
    Depth = list_to_integer(D),
    [run(Q,Rounds,Depth) || Q <- [on_heap,off_heap]].

run(Q,Rounds,D) ->
    B = << <<(X rem 251)>> || X <- lists:seq(0,4095) >>,
    {Removed,Late} = lists:foldl(fun(I,{A,L}) ->
        {Won,Missing} = trial(I rem 3,Q,D,B),
        {A+Won,L+Missing}
    end,{0,0},lists:seq(0,Rounds-1)),
    io:format("verified ~w ~w ~w ~w ~w~n",[Q,Rounds,D,Removed,Late]).

trial(Phase,Q,D,B) ->
    Owner = self(),
    P = spawn(fun() ->
        process_flag(trap_exit,true),
        process_flag(message_queue_data,Q),
        Owner ! {ready,self()},
        receive start -> ok end,
        {message_queue_len,D} = process_info(self(),message_queue_len),
        true = erlang:garbage_collect(),
        Owner ! {armed,self()},
        receive go -> ok end,
        [begin erlang:garbage_collect(),erlang:yield() end || _ <- lists:seq(1,4)],
        receive never -> error(unexpected) end
    end),
    receive {ready,P} -> ok after 60000 -> error(ready) end,
    Permanent = monitor(process,P),
    Raced = monitor(process,P),
    Flushed = monitor(process,P),
    [P ! {J,B} || J <- lists:seq(0,D-1)],
    P ! start,
    receive {armed,P} -> ok after 60000 -> error(armed) end,
    K = spawn(fun() ->
        receive go -> ok end,
        case Phase of 0 -> receive progress -> ok end; _ -> ok end,
        exit(P,kill),
        Owner ! {sent,self()}
    end),
    P ! go,
    K ! go,
    case Phase of 1 -> killed(P,Permanent); _ -> ok end,
    Dynamic = monitor(process,P),
    [begin
        P ! {D+J,B},
        case J == D div 2 of true -> K ! progress; false -> ok end
    end || J <- lists:seq(0,D-1)],
    Won = demonitor(Raced,[info]),
    demonitor(Flushed,[flush,info]),
    receive {sent,K} -> ok after 60000 -> error(kill) end,
    case Phase of 1 -> ok; _ -> killed(P,Permanent) end,
    Post = monitor(process,P),
    Missing = receive
        {'DOWN',Dynamic,process,P,noproc} when Phase /= 0 -> 1;
        {'DOWN',Dynamic,process,P,killed} when Phase /= 1 -> 0
    after 60000 -> error(dynamic_monitor) end,
    case Won of false -> killed(P,Raced); true -> ok end,
    receive {'DOWN',Post,process,P,noproc} -> ok after 60000 -> error(post) end,
    [false = demonitor(Ref,[info]) || Ref <- [Permanent,Raced,Flushed,Dynamic,Post]],
    receive {'DOWN',_,_,_,_} -> error(extra_down) after 0 -> ok end,
    B = << <<(X rem 251)>> || X <- lists:seq(0,4095) >>,
    {case Won of true -> 1; false -> 0 end,Missing}.

killed(P,Ref) ->
    receive {'DOWN',Ref,process,P,killed} -> ok after 60000 -> error({missing,P,Ref}) end.
