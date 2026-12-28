#!/usr/bin/env escript
-mode(compile).

main([Dir,Out]) ->
    {ok,V} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(V),
    {module,tuple_promotion} = code:load_abs(filename:join(Dir,"tuple_promotion")),
    Limits = [500,828,830,831,832,833,834,835,836,840,850,975,980,1600],
    Rows = [one(N,S,K) || N <- lists:seq(116,130), S <- Limits, K <- [true,false]],
    ok = file:write_file(Out,term_to_binary(Rows),[exclusive]),
    io:format("OTP ~s rows=~p~n",[string:trim(V),length(Rows)]).

one(N,S,K) ->
    Max = #{size=>S,kill=>K,error_logger=>false},
    Opts = [monitor,{min_heap_size,233},{max_heap_size,Max}],
    {P,M} = spawn_opt(tuple_promotion,promotion,[self(),N],Opts),
    {State,Storage} = receive
        ready ->
            {Stats,Layout} = waiting(P,2000),
            P ! check,
            receive
                done ->
                    receive {'DOWN',M,process,P,normal} -> {Stats,Layout}
                    after 5000 -> error(no_down) end;
                {'DOWN',M,process,P,Why} -> {{after_ready,Why},Layout}
            after 5000 -> error(no_done) end;
        {'DOWN',M,process,P,Why} -> {Why,undefined}
    after 10000 -> error(no_result) end,
    io:format("~p ~p ~p ~p ~p~n",[N,S,K,State,Storage]),
    {promotion,N,S,K,Opts,State,Storage}.

waiting(_,0) -> error(no_wait);
waiting(P,N) ->
    case process_info(P,[status,heap_size,total_heap_size,stack_size,garbage_collection_info]) of
        [{status,waiting},{heap_size,H},{total_heap_size,T},{stack_size,S},{garbage_collection_info,I}] ->
            Layout = list_to_tuple([proplists:get_value(K,I) || K <- [old_heap_block_size,old_heap_size,mbuf_size]]),
            {{H,T,S},{{H,T,S},Layout}};
        undefined -> error(no_process);
        _ -> receive after 1 -> waiting(P,N-1) end
    end.
