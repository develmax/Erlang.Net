#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_log}=code:load_abs(filename:join(Dir,"proc_log")),
    Previous=erlang:system_flag(system_logger,self()),
    try
        Rows=[one(K,S,N)||K<-[true,false],S<-[false,true],N<-[465,466,467,529,530,531]],
        receive {log,error,_,_,_}=Extra -> error({extra,Extra}) after 100 -> ok end,
        ok=file:write_file(Path,term_to_binary(Rows)),
        lists:foreach(fun verify/1,Rows),
        io:format("ok ordinary rows=~B~n",[length(Rows)])
    after erlang:system_flag(system_logger,Previous) end.

one(Kill,Shared,Limit) ->
    Map=#{size=>Limit,kill=>Kill,error_logger=>true,include_shared_binaries=>Shared},
    Options=[monitor,{min_heap_size,233},{fullsweep_after,0},{max_heap_size,Map}],
    Binary=binary:copy(<<73>>,512),
    {Pid,Ref}=spawn_opt(proc_log,collect,[Binary],Options),
    Reason=receive {'DOWN',Ref,process,Pid,Why} -> Why after 5000 -> error({down,Map}) end,
    Wait=case rejected(Shared,Limit) of true->1000;false->0 end,
    Notice=receive
        {log,error,_,[Pid,Limit,Words,Kill,true,Count,Details,_],_} ->
            {Words,Count,proplists:get_value(heap_block_size,Details),proplists:get_value(old_heap_block_size,Details)}
    after Wait -> none end,
    Row={{Kill,Shared,Limit},Reason,Notice},
    io:format("~w~n",[Row]),
    Row.

rejected(Shared,Limit) ->
    Peak=466+case Shared of true -> 512 div erlang:system_info(wordsize); false -> 0 end,
    Limit<Peak.

verify({{Kill,Shared,Limit},Reason,Notice}) ->
    Expected=case rejected(Shared,Limit) of true -> {466,0,466,0};false -> none end,
    Expected=Notice,
    case Kill andalso rejected(Shared,Limit) of true -> killed=Reason;false -> normal=Reason end.
