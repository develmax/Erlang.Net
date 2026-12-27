#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_budget}=code:load_abs(filename:join(Dir,"proc_budget")),
    Previous=erlang:system_flag(system_logger,self()),
    try
        Rows=[one(K,L,S,N) || K<-[true,false], L<-[false,true], S<-[false,true],
                               N<-[232,233,234,302,303,304,366,367,368]],
        receive {log,error,_,_,_}=Extra -> error({extra,Extra}) after 100 -> ok end,
        ok=file:write_file(Path,term_to_binary(Rows)),
        lists:foreach(fun verify/1,Rows),
        io:format("ok readonly rows=~B~n",[length(Rows)])
    after erlang:system_flag(system_logger,Previous) end.

one(Kill,Log,Shared,Limit) ->
    Map=#{size=>Limit,kill=>Kill,error_logger=>Log,include_shared_binaries=>Shared},
    Options=[monitor,{min_heap_size,233},{fullsweep_after,24},{max_heap_size,Map}],
    Binary=binary:copy(<<73>>,512),
    Result=try spawn_opt(proc_budget,enter,[self(),proc_lib,Binary],Options) of
        {Pid,Ref} -> run(Pid,Ref,Map)
    catch error:Why -> {error,Why} end,
    Row={{Kill,Log,Shared,Limit},Result},
    io:format("~w~n",[Row]),
    Row.

run(Pid,Ref,#{size:=Limit,kill:=Kill}=Map) ->
    receive ready -> ok after 5000 -> error({ready,Map}) end,
    Pid ! go,
    Sleep=snapshot(Pid,true,Map,4000),
    Pid ! wake,
    {Active,Reason}=receive
        {'DOWN',Ref,process,Pid,Why} -> {none,Why};
        awake ->
            State=snapshot(Pid,false,Map,4000),
            case not Kill andalso Limit==233 of
                true -> exit(Pid,kill);
                false -> Pid ! release
            end,
            receive {'DOWN',Ref,process,Pid,Why} -> {State,Why} after 5000 -> error({down,Map}) end
    after 5000 -> error({resume,Map}) end,
    Peak=303+case maps:get(include_shared_binaries,Map) of true->512 div erlang:system_info(wordsize);false->0 end,
    Wait=case maps:get(error_logger,Map) andalso Limit<Peak of true->3000;false->0 end,
    Notice=receive
        {log,error,_,[Pid,Limit,Words,Kill,true,Count,Details,_],_} ->
            {Words,Count,proplists:get_value(heap_block_size,Details),proplists:get_value(old_heap_block_size,Details)}
    after Wait -> none end,
    {Sleep,Active,Reason,Notice}.

verify({{_,_,_,232},{error,badarg}}) -> ok;
verify({{Kill,Log,Shared,Limit},{{24,24,0},Active,Reason,Notice}}) when Limit >= 233 ->
    Peak=303+case Shared of true->512 div erlang:system_info(wordsize);false->0 end,
    %% erl_gc.c:3738-3795 adds overhead only in the threshold predicate.
    Expected=case Log andalso Limit<Peak of true -> {303,1,257,51}; false -> none end,
    Expected=Notice,
    case Kill andalso Limit<Peak of
        true -> none=Active,killed=Reason;
        false ->
            {233,284,1}=Active,
            case not Kill andalso Limit==233 of true -> killed=Reason; false -> normal=Reason end
    end.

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
