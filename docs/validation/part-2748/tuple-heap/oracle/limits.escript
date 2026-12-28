#!/usr/bin/env escript
-mode(compile).

main([Dir, Out]) ->
    {ok, Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    {module,tuple_heap} = code:load_abs(filename:join(Dir,"tuple_heap")),
    Basic = [{repeat,[0,33,34,55,56,74,91]}, {packed,[37,38,39,40,41]}],
    Range = [{repeat,[56]}, {packed,[39,40,41]}],
    Edges = [{repeat,33,466}, {repeat,34,609}, {repeat,56,609},
             {packed,38,466}, {packed,39,609}, {packed,40,609}, {packed,41,731}],
    Short = [465,466,469,500,608,609,610,612,613,650],
    Long = [0,466,500,608,609,610,612,613,650,720,730,731,732,734,740,800,
            840,841,842,845,850,987,1200,1500,2048,4096,8192,65536],
    Retained = [{again,[0,38,40,41,62,63]}, {shared,[0,33,34,62,63,95,125]},
                {packed,[46,62]}, {filled,[0]}, {snapshot,[0,33]}],
    Budgets = [374,466,500,609,612,731,900],
    Points = lists:usort([{F,N,S} || {F,Ns} <- Basic, N <- Ns, S <- Short] ++
                         [{F,N,S} || {F,Ns} <- Range, N <- Ns, S <- Long] ++
                         [{F,N,S} || {F,N,Peak} <- Edges, S <- [Peak-1,Peak,2048]] ++
                         [{F,N,S} || {F,Ns} <- Retained, N <- Ns, S <- Budgets] ++
                         [{packed,41,501}]),
    Rows = [observe(F,N,S,K) || {F,N,S} <- Points, K <- [true,false]],
    ok = file:write_file(Out,term_to_binary(Rows),[exclusive]),
    io:format("~B unique workers~n",[length(Rows)]).

observe(F,N,S,K) ->
    Max = #{size=>S,kill=>K,error_logger=>false},
    Opts = [monitor,{min_heap_size,233},{max_heap_size,Max}],
    {Pid,Ref} = spawn_opt(tuple_heap,F,[self(),N],Opts),
    State = receive
        ready ->
            Sizes = waiting(Pid,2000),
            Pid ! check,
            receive
                done -> receive {'DOWN',Ref,process,Pid,normal} -> Sizes after 12000 -> error(no_exit) end;
                {'DOWN',Ref,process,Pid,killed} when K -> {after_ready,killed}
            after 12000 -> error(no_reply)
            end;
        {'DOWN',Ref,process,Pid,killed} when K -> killed
    after 12000 -> error({no_result,F,N,S,K})
    end,
    {F,N,S,K,Opts,State}.

waiting(_,0) -> error(no_wait);
waiting(Pid,N) ->
    case process_info(Pid,[status,heap_size,total_heap_size,stack_size]) of
        [{status,waiting},{heap_size,H},{total_heap_size,T},{stack_size,S}] -> {H,T,S};
        _ -> receive after 1 -> waiting(Pid,N-1) end
    end.
