%% OTP 29.2.1 growth and shrink thresholds, including unfix and full cleanup.
-module(ets_capacity).
-export([run/1,worker/3]).

run(large) -> cases(erase,[4352,4353],[]);
run(Mode) -> cases(Mode,[0,255,256,257,258,511,999,1025,2303,2304,2305,2309,2310,2311,2400],[]).

cases(_,[],Acc) -> Acc;
cases(Mode,[N|Ns],Acc) ->
    {Pid,Mon}=spawn_opt(?MODULE,worker,[self(),Mode,N],[monitor,{min_heap_size,196650}]),
    Row=receive
        {Pid,Answer} -> Answer;
        {'DOWN',Mon,process,Pid,Reason} -> error({N,Reason})
    after 15000 -> error({deadline,N}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 15000 -> error({no_exit,N}) end,
    cases(Mode,Ns,[Row|Acc]).

rows(0,Acc) -> Acc;
rows(N,Acc) -> rows(N-1,[{N,7}|Acc]).

worker(Parent,Mode,N) ->
    T=ets:new(t,[set]),
    Data=rows(N,[]),
    Ops=case Mode of
        erase -> [base,fill,remove,drop,drop2,last,drop3,reset];
        fixed -> [base,fill,fix,clear,unfix,drop,last,drop3,reset];
        refill -> [base,fix,fill,unfix,last,second,drop,drop2,reset]
    end,
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Result=measure(Ops,T,Data,[]),
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    true=ets:delete(T),
    Parent ! {self(),{N,Result}}.

measure([],_,_,Acc) -> Acc;
measure([Op|Ops],T,Data,Acc) ->
    true=erlang:bump_reductions(4000),
    {reductions,A}=process_info(self(),reductions),
    Result=case Op of
        base -> ok;
        fill -> ets:insert(T,Data);
        fix -> ets:safe_fixtable(T,true);
        clear -> ets:internal_delete_all(T,undefined);
        unfix -> ets:safe_fixtable(T,false);
        remove -> ets:internal_select_delete(T,[{{'_','_'},[],[true]}]);
        drop -> ets:delete(T,1);
        drop2 -> ets:delete(T,2);
        last -> ets:insert(T,{-1,test});
        second -> ets:insert(T,{-2,test});
        drop3 -> ets:delete(T,-1);
        reset -> ets:internal_delete_all(T,undefined)
    end,
    {reductions,B}=process_info(self(),reductions),
    Size=ets:info(T,size),
    Buckets=element(1,ets:info(T,stats)),
    measure(Ops,T,Data,[{Op,B-A,{Result,Size,Buckets}}|Acc]).
