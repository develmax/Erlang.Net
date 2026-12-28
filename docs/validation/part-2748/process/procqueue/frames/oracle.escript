#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_queue}=code:load_abs(filename:join(Dir,"proc_queue")),
    Rows=[{Case,run(Case)} || Case<-cases()],
    ok=file:write_file(Path,term_to_binary(Rows)),
    io:format("ok otp rows=~B~n",[length(Rows)]).

cases() ->
    [{F,D,S,N,H,T,Q} || F<-[erlang,proc_lib], D<-[queued,later], S<-[none,keep],
       N<-[0,1,3], H<-[233,4185], T<-[1,24], Q<-[on_heap,off_heap]].

run({Module,Delivery,Seed,N,Heap,Threshold,Queue}) ->
    {P,M}=spawn_opt(proc_queue,prepare,[self(),Module,Delivery,Seed,N],
                    [monitor,{min_heap_size,Heap},{fullsweep_after,Threshold},{message_queue_data,Queue}]),
    expect(ready,P,M),
    wait(P,prepare,5000),
    Before=info(P),
    P ! start,
    Sleep=case Delivery of
        queued -> direct;
        later ->
            wait(P,hibernate,5000),
            Snapshot=info(P),
            P ! wake,
            P ! sentinel,
            Snapshot
    end,
    expect(awake,P,M),
    wait(P,wake,5000),
    Awake=info(P),
    Expected=case Seed of keep->{P,N}; none->undefined end,
    Dict=case Seed of keep->[{0,Expected}]; none->[] end,
    {dictionary,Dict}=process_info(P,dictionary),
    P ! release,
    case os:getenv("SAVED_LOCALS") of
        "1" -> expect({done,P,Expected},P,M);
        "0" -> ok
    end,
    expect({'DOWN',M,process,P,normal},P,M),
    {Before,Sleep,Awake}.

expect(Expected,P,M) ->
    receive
        Expected -> ok;
        {'DOWN',M,process,P,Reason} -> error({early_exit,Reason});
        Other -> error({unexpected,Expected,Other})
    after 12000 -> error({missed,Expected})
    end.

wait(P,Name,0) -> error({never_waited,Name,process_info(P,status)});
wait(P,Name,N) ->
    case process_info(P,[status,current_function]) of
        [{status,waiting},{current_function,{erlang,hibernate,3}}] when Name=:=hibernate -> ok;
        [{status,waiting},_] when Name=/=hibernate -> ok;
        undefined -> error(early_exit);
        _ -> receive after 1 -> wait(P,Name,N-1) end
    end.

info(P) ->
    Self=self(),
    {monitored_by,[Self]}=process_info(P,monitored_by),
    {links,[]}=process_info(P,links),
    process_info(P,[garbage_collection,heap_size,total_heap_size,messages]).
