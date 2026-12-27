#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_budget}=code:load_abs(filename:join(Dir,"proc_budget")),
    Previous=erlang:system_flag(system_logger,self()),
    try
        Rows=[one(H,K,L,S,N) || H<-[0,24], K<-[true,false], L<-[false,true],
                                  S<-[true,false], N<-[233,245,246,252,253,258]],
        receive {log,error,_,_,_}=Extra -> error({extra,Extra}) after 100 -> ok end,
        ok=file:write_file(Path,term_to_binary(Rows)),
        io:format("ok notices rows=~B~n",[length(Rows)])
    after
        erlang:system_flag(system_logger,Previous)
    end.

one(H,Kill,Log,Shared,Limit) ->
    Map=#{size=>Limit,kill=>Kill,error_logger=>Log,include_shared_binaries=>Shared},
    Options=[monitor,{min_heap_size,233},{fullsweep_after,H}],
    Parent=self(),
    {Pid,Ref}=case Shared of
        true -> spawn_opt(fun() ->
                          process_flag(max_heap_size,Map),
                          proc_budget:enter(Parent,proc_lib,none)
                      end,Options);
        false -> spawn_opt(proc_budget,enter,[Parent,proc_lib,none],[{max_heap_size,Map}|Options])
    end,
    receive ready -> ok after 5000 -> error(ready) end,
    Pid ! go,
    {13,13,0}=snapshot(Pid,true,Map,4000),
    Pid ! wake,
    {Peak,Total,Minor}=case H of 0->{246,233,0};24->{253,245,1} end,
    Rejected=Kill andalso Limit<Peak,
    Interrupted=not Kill andalso Shared andalso Limit==233,
    Reason=case {Rejected,Interrupted} of
        {true,_} -> killed;
        {false,_} ->
            receive awake -> ok after 5000 -> error({awake,H,Map}) end,
            {233,Total,Minor}=snapshot(Pid,false,Map,4000),
            case Interrupted of
                true -> exit(Pid,kill),killed;
                false -> Pid ! release,normal
            end
    end,
    receive {'DOWN',Ref,process,Pid,Why} -> Reason=Why after 5000 -> error({down,H,Map}) end,
    Notice=case Log andalso Limit<Peak of
        false -> none;
        true -> receive
            {log,error,_,[Pid,Limit,Words,Kill,true,Count,Details,_],_} ->
                {Words,Count,proplists:get_value(heap_block_size,Details),proplists:get_value(old_heap_block_size,Details)}
            after 3000 -> error({no_log,H,Map}) end
    end,
    Expected=case {Log andalso Limit<Peak,H} of
        {false,_}->none;
        {true,0}->{246,1,246,0};
        {true,24}->{253,1,246,12}
    end,
    Expected=Notice,
    {{H,Kill,Log,Shared,Limit},Reason,Notice}.

snapshot(Pid,_,_,0) -> error({waiting,process_info(Pid)});
snapshot(Pid,Sleeping,Map,N) ->
    case process_info(Pid,[status,current_function,heap_size,total_heap_size,garbage_collection]) of
        [{status,waiting},{current_function,MFA},{heap_size,H},{total_heap_size,T},{garbage_collection,G}]
          when not Sleeping; MFA=:={erlang,hibernate,3} ->
            Map=proplists:get_value(max_heap_size,G),
            {H,T,proplists:get_value(minor_gcs,G)};
        undefined -> error({died,Map});
        _ -> receive after 1 -> snapshot(Pid,Sleeping,Map,N-1) end
    end.
