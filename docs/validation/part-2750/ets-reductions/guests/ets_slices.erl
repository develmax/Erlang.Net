%% Force a fresh slice and an explicit gap before the same table operation.
-module(ets_slices).
-export([run/1,worker/3]).
run(Mode) ->
    {Kind,Count}=case Mode of
        tree_999 -> {ordered_set,999};
        tree_1000 -> {ordered_set,1000};
        tree_1001 -> {ordered_set,1001};
        tree_1999 -> {ordered_set,1999};
        tree_2000 -> {ordered_set,2000};
        tree_2001 -> {ordered_set,2001};
        tree_2002 -> {ordered_set,2002};
        hash_999 -> {set,999};
        hash_1000 -> {set,1000};
        hash_1001 -> {set,1001};
        hash_2001 -> {set,2001}
    end,
    {Pid,Mon}=spawn_opt(?MODULE,worker,[self(),Kind,Count], [monitor,{min_heap_size,196650}]),
    Data=receive
        {Pid,Answer} -> Answer;
        {'DOWN',Mon,process,Pid,Reason} -> error({Count,Reason})
    after 15000 -> error({deadline,Count}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> Data after 15000 -> error({no_exit,Count}) end.

rows(0,Acc) -> Acc;
rows(N,Acc) -> rows(N-1,[{N,7}|Acc]).

worker(Parent,Kind,Count) ->
    T=ets:new(test,[Kind]),
    true=ets:insert(T,rows(Count,[])),
    S=[{{'_','_'},[],[true]}],
    G=[{{'_','_'},[false],[true]}],
    R=[{{'_','_'},[],['$_']}],
    Pads=[0,1,2,3,997,998,999,1000,1001,1997,1998,1999,2000,2001,
          2997,2998,2999,3000,3001,3996,3997,3998,3999],
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Data=cases(Pads,T,S,G,R,[]),
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Count=ets:info(T,size),
    true=ets:delete(T),
    Parent ! {self(),Data}.

cases([],_,_,_,_,Acc) -> Acc;
cases([Pad|Pads],T,S,G,R,Acc) ->
    Results=measure([base,count,reject,delete,wrapper,replace],T,S,G,R,Pad,[]),
    cases(Pads,T,S,G,R,[{Pad,Results}|Acc]).

measure([],_,_,_,_,_,Acc) -> Acc;
measure([Op|Ops],T,S,G,R,Pad,Acc) ->
    true=erlang:bump_reductions(4000),
    true=erlang:bump_reductions(Pad),
    {reductions,Start}=process_info(self(),reductions),
    Value=case Op of
        base -> ok;
        count -> ets:select_count(T,S);
        reject -> ets:select(T,G);
        delete -> ets:internal_select_delete(T,G);
        wrapper -> ets:select_delete(T,G);
        replace -> ets:select_replace(T,R)
    end,
    {reductions,Stop}=process_info(self(),reductions),
    measure(Ops,T,S,G,R,Pad,[{Op,Stop-Start,Value}|Acc]).
