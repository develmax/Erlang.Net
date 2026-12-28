%% Unchanged keys through three public continuations and tab2list wrappers.
-module(ets_chunks).
-export([run/1,worker/3]).

run(Mode) -> cases(Mode,[0,1,2,3,4,5,6,9,10,11,12,18,19,20,21,31,73],[]).

cases(_,[],Acc) -> Acc;
cases(Mode,[N|Ns],Acc) ->
    {Pid,Mon}=spawn_opt(?MODULE,worker,[self(),Mode,N],[monitor,{min_heap_size,196650}]),
    Row=receive
        {Pid,Answer} -> Answer;
        {'DOWN',Mon,process,Pid,Reason} -> error({N,Reason})
    after 15000 -> error({deadline,N}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 15000 -> error({no_exit,N}) end,
    cases(Mode,Ns,[Row|Acc]).

rows(0,_,Acc) -> Acc;
rows(N,bag,Acc) -> rows(N-1,bag,[{N,1},{N,2},{N,3}|Acc]);
rows(N,duplicate_bag,Acc) -> rows(N-1,duplicate_bag,[{N,1},{N,2},{N,1}|Acc]);
rows(N,Kind,Acc) -> rows(N-1,Kind,[{N,7}|Acc]).

worker(Parent,Mode,N) ->
    Options=case Mode of
        parallel -> [set,{write_concurrency,true}];
        compressed -> [set,compressed];
        _ -> [Mode]
    end,
    T=ets:new(t,Options),
    true=ets:insert(T,rows(N,Mode,[])),
    Ops=[base,tab2list,objects,match,select,reverse,missing,one,keys,last],
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Result=measure(Ops,T,[]),
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    true=ets:delete(T),
    Parent ! {self(),{N,Result}}.

measure([],_,Acc) -> Acc;
measure([Op|Ops],T,Acc) ->
    true=erlang:bump_reductions(4000),
    {reductions,A}=process_info(self(),reductions),
    Result=case Op of
        base -> ok;
        tab2list -> ets:tab2list(T);
        objects -> ets:match_object(T,'_',2);
        match -> ets:match(T,{'$1','$2'},2);
        select -> ets:select(T,[{'_',[],['$_']}],2);
        reverse -> ets:select_reverse(T,[{'_',[],['$_']}],2);
        missing -> ets:select(T,[{{-1,'_'},[],['$_']}],2);
        one -> ets:select(T,[{{3,'_'},[],['$_']}],2);
        keys -> ets:select(T,[{{1,'_'},[],['$_']},{{3,'_'},[],['$_']},{{5,'_'},[],['$_']}],2);
        last -> ets:select(T,[{'_',[],['$_']}],10)
    end,
    {reductions,B}=process_info(self(),reductions),
    More=step(Op,first,B-A,Result,Acc),
    measure(Ops,T,More).

step(Op,Phase,Cost,'$end_of_table',Acc) -> [{{Op,Phase},Cost,done}|Acc];
step(Op,Phase,Cost,{Data,'$end_of_table'},Acc) -> [{{Op,Phase},Cost,{Data,done}}|Acc];
step(Op,Phase,Cost,{Data,Cursor},Acc) ->
    More=[{{Op,Phase},Cost,{Data,more}}|Acc],
    case Phase of
        first -> next(Op,second,Cursor,More);
        second -> next(Op,third,Cursor,More);
        third -> More
    end;
step(Op,Phase,Cost,Result,Acc) -> [{{Op,Phase},Cost,Result}|Acc].

next(Op,Phase,Cursor,Acc) ->
    true=erlang:bump_reductions(4000),
    {reductions,A}=process_info(self(),reductions),
    Result=case Op of
        objects -> ets:match_object(Cursor);
        match -> ets:match(Cursor);
        reverse -> ets:select_reverse(Cursor);
        _ -> ets:select(Cursor)
    end,
    {reductions,B}=process_info(self(),reductions),
    step(Op,Phase,B-A,Result,Acc).
