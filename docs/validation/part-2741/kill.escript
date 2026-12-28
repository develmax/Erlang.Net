#!/usr/bin/env escript
%%! +S 4:4
-mode(compile).

main([Count,Depth]) ->
    N = list_to_integer(Count),
    D = list_to_integer(Depth),
    [run(Q,N,D) || Q <- [on_heap,off_heap]].

run(Q,N,D) ->
    Owner = self(),
    B = << <<(X rem 251)>> || X <- lists:seq(0,65535) >>,
    Children = [begin
        P = spawn(fun() ->
            process_flag(trap_exit,true),
            process_flag(message_queue_data,Q),
            Owner ! {ready,self()},
            receive check -> ok after 60000 -> error(check_timeout) end,
            true = erlang:garbage_collect(),
            {message_queue_len,D} = process_info(self(),message_queue_len),
            Owner ! {full,self()},
            receive never -> unexpected end
        end),
        receive {ready,P} -> ok after 60000 -> error(ready_timeout) end,
        Refs = [monitor(process,P), monitor(process,P)],
        [P ! {I,B} || I <- lists:seq(0,D-1)],
        P ! check,
        {P,Refs}
    end || _ <- lists:seq(1,N)],
    [receive {full,P} -> ok after 60000 -> error(full_timeout) end || {P,_} <- Children],
    {A,Z} = lists:split(N div 2,Children),
    [begin
        [exit(P,kill) || {P,_} <- Group],
        [begin
            receive {'DOWN',R,process,P,killed} -> ok after 60000 -> error(down_timeout) end,
            false = demonitor(R,[info])
        end || {P,Refs} <- Group, R <- Refs],
        B = << <<(X rem 251)>> || X <- lists:seq(0,65535) >>
    end || Group <- [A,Z]],
    receive {'DOWN',_,_,_,_} -> error(duplicate) after 0 -> ok end,
    io:format("verified ~w ~w ~w ~w killed~n",[Q,N,D,N*2]).
