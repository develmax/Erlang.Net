%% OTP-29.2.1 writes, successful and blocked insertion, and cleanup.
-module(ets_changes).
-export([run/1,worker/4]).
run(hash) -> run(set,[255,256,257,999,1000,1001,2001]);
run(tree) -> run(ordered_set,[255,256,257,999,1000,1001,2001]);
run(Kind) -> run(Kind,[0,1,2,3,4,5,6,7,8,9,10,11,13,14,15,16,17,23,24,25,31,32,33,63,64,65]).
run(Kind,Counts) -> cases(Kind,Counts,[]).

cases(_,[],Acc) -> Acc;
cases(Kind,[Count|Rest],Acc) ->
    {Pid,Mon} = spawn_opt(?MODULE,worker,[self(),Count,Kind,121536],
                          [monitor,{min_heap_size,121536}]),
    Row = receive
              {Pid,Answer} -> Answer;
              {'DOWN',Mon,process,Pid,Reason} -> error({Count,Reason})
          after 15000 -> error({deadline,Count}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 15000 -> error({no_exit,Count}) end,
    cases(Kind,Rest,[Row|Acc]).

rows(0,Acc) -> Acc;
rows(N,Acc) -> rows(N-1,[{N,7}|Acc]).

worker(Parent,Count,Kind,_) ->
    Rows=rows(Count,[]),
    T=ets:new(w,[Kind]),
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Result=measure([base,first,again,blocked,continue,delete_all,reclear,
                    insert_new,reject,match_delete,clear,refill,fix,fixed,fixed_empty,unfix,
                    last,insert_last,drop_last],T,Rows,Count,[]),
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    true=ets:delete(T),
    Parent ! {self(),{Count,Result}}.

measure([],_,_,_,Acc) -> Acc;
measure([Op|Ops],T,Rows,N,Acc) ->
    true=erlang:bump_reductions(4000),
    {reductions,Start}=process_info(self(),reductions),
    Raw=case Op of
        base -> ok;
        first -> ets:insert(T,Rows);
        again -> ets:insert(T,Rows);
        blocked -> ets:insert_new(T,Rows);
        continue -> ets:internal_delete_all(T,87);
        delete_all -> ets:delete_all_objects(T);
        reclear -> ets:internal_delete_all(T,undefined);
        insert_new -> ets:insert_new(T,Rows);
        reject -> ets:select_delete(T,[{'_',[false],[true]}]);
        match_delete -> ets:match_delete(T,{'_',missing});
        clear -> ets:select_delete(T,[{'_',[],[true]}]);
        refill -> ets:insert(T,Rows);
        fix -> ets:safe_fixtable(T,true);
        fixed -> ets:internal_delete_all(T,undefined);
        fixed_empty -> ets:internal_delete_all(T,undefined);
        unfix -> ets:safe_fixtable(T,false);
        last -> ets:insert(T,{N,8});
        insert_last -> ets:insert_new(T,Rows);
        drop_last -> ets:delete_all_objects(T)
    end,
    {reductions,Stop}=process_info(self(),reductions),
    Size=ets:info(T,size),
    measure(Ops,T,Rows,N,[{Op,Stop-Start,{Raw,Size}}|Acc]).
