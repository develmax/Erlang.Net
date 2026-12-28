%% Exercise empty and rejected scans separately from successful key lookups.
-module(arithmetic_bounds).
-export([run/1,worker/4]).

run(Mode) ->
    cases(Mode,[0,1,2,3,6,10,11,17,41,73],0,[]).

cases(_,[],_,Acc) -> Acc;
cases(Mode,[Inputs|Rest],N,Acc) ->
    {Pid,Mon} = spawn_opt(?MODULE,worker,[self(),N,Inputs,Mode],
                          [monitor,{min_heap_size,121536}]),
    Row = receive
              {Pid,Answer} -> Answer;
              {'DOWN',Mon,process,Pid,Reason} -> error({N,Reason})
          after 15000 -> error({deadline,N}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 15000 -> error({no_exit,N}) end,
    cases(Mode,Rest,N+1,[Row|Acc]).

rows(0,_,Acc) -> Acc;
rows(I,Mode,Acc) ->
    K={I rem 3,I},
    Rest=case Mode of
        bag -> [{K,lo},{K,hi}|Acc];
        duplicate_bag -> [{K,lo},{K,lo},{K,hi}|Acc];
        _ -> [{K,lo}|Acc]
    end,
    rows(I-1,Mode,Rest).

operations(Mode) ->
    Replace=case Mode of bag -> []; _ -> [replace_absent,replace_partial,replace_mixed,replace_guard] end,
    [base,select_guard,guard_chunk,guard_reverse,count_guard,delete_guard,
     select_impossible,chunk_impossible,count_impossible,
     absent_chunk,absent_reverse,delete_absent,
     select_pair,pair_chunk,pair_reverse,pair_count,
     select_partial,partial_count,partial_reverse,partial_chunk,partial_chunk_reverse,
     select_sparse,sparse_chunk,sparse_reverse,sparse_count,
     match_no_row,match_object_bound,match_object_absent,
     match_chunk_absent,match_object_chunk_absent,
     internal_clear,wrapper_clear,wrapper_cleared] ++ Replace ++
    [wrapper_bound,wrapper_partial,wrapper_wild,wrapper_again].

worker(Parent,N,Count,Mode) ->
    Rows=rows(Count,Mode,[]),
    T=ets:new(bounds,[Mode]),
    W=ets:new(wrapper,[Mode]),
    I=ets:new(internal,[Mode]),
    true=ets:insert(T,Rows),
    true=ets:insert(W,Rows),
    true=ets:insert(I,Rows),
    Ops=operations(Mode),
    {heap_size,Size}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Results=measure(Ops,T,W,I,[]),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    {heap_size,Size}=process_info(self(),heap_size),
    0=ets:info(T,size),
    0=ets:info(W,size),
    0=ets:info(I,size),
    true=ets:delete(T),true=ets:delete(W),true=ets:delete(I),
    Parent ! {self(),{N,Results}}.

measure([],_,_,_,Acc) -> Acc;
measure([Op|Ops],T,W,I,Acc) ->
    Guard=[{{'_','_'},[false],[true]}],
    Impossible=[{not_a_tuple,[],[true]}],
    Missing=[{{{1,-1},'_'},[],[true]}],
    Pair=[{{{1,1},'_'},[],[true]},{{{0,6},'_'},[],[true]}],
    Partial=[{{{1,'_'},'_'},[],[true]}],
    Sparse=[{{{1,'_'},lo},[],[true]},{{{2,'_'},lo},[],[true]}],
    {reductions,Start}=process_info(self(),reductions),
    Raw=case Op of
        base -> ok;
        select_guard -> ets:select(T,Guard);
        guard_chunk -> ets:select(T,Guard,1);
        guard_reverse -> ets:select_reverse(T,Guard,10);
        count_guard -> ets:select_count(T,Guard);
        delete_guard -> ets:internal_select_delete(T,Guard);
        select_impossible -> ets:select(T,Impossible);
        chunk_impossible -> ets:select(T,Impossible,5);
        count_impossible -> ets:select_count(T,Impossible);
        absent_chunk -> ets:select(T,Missing,1);
        absent_reverse -> ets:select_reverse(T,Missing);
        delete_absent -> ets:internal_select_delete(T,Missing);
        select_pair -> ets:select(T,Pair);
        pair_chunk -> ets:select(T,Pair,1);
        pair_reverse -> ets:select_reverse(T,Pair,1);
        pair_count -> ets:select_count(T,Pair);
        select_partial -> ets:select(T,Partial);
        partial_count -> ets:select_count(T,Partial);
        partial_reverse -> ets:select_reverse(T,Partial);
        partial_chunk -> ets:select(T,Partial,4);
        partial_chunk_reverse -> ets:select_reverse(T,Partial,4);
        select_sparse -> ets:select(T,Sparse);
        sparse_chunk -> ets:select(T,Sparse,3);
        sparse_reverse -> ets:select_reverse(T,Sparse,3);
        sparse_count -> ets:select_count(T,Sparse);
        match_no_row -> ets:match(T,{'_',absent});
        match_object_bound -> ets:match_object(T,{{1,1},lo});
        match_object_absent -> ets:match_object(T,{{1,-1},'_'});
        match_chunk_absent -> ets:match(T,{'_',absent},2);
        match_object_chunk_absent -> ets:match_object(T,{'_',absent},2);
        internal_clear -> ets:internal_delete_all(I,undefined);
        wrapper_clear -> ets:select_delete(W,[{'_',[],[true]}]);
        wrapper_cleared -> ets:select_delete(W,[{'_',[],[true]}]);
        replace_absent -> ets:select_replace(T,[{{{1,-1},'_'},[],['$_']}]);
        replace_partial -> ets:select_replace(T,[{{{1,'_'},'_'},[],['$_']}]);
        replace_mixed -> ets:select_replace(T,[{{{0,'_'},lo},[],['$_']},{{{1,'_'},hi},[],['$_']}]);
        replace_guard -> ets:select_replace(T,[{{'_','_'},[false],['$_']}]);
        wrapper_bound -> ets:select_delete(T,[{{{1,1},'_'},[],[true]}]);
        wrapper_partial -> ets:select_delete(T,Partial);
        wrapper_wild -> ets:select_delete(T,[{{'_','_'},[],[true]}]);
        wrapper_again -> ets:select_delete(T,Guard)
    end,
    {reductions,Stop}=process_info(self(),reductions),
    Value=case Raw of {Chunk,_} -> Chunk; Other -> Other end,
    measure(Ops,T,W,I,[{Op,Stop-Start,Value}|Acc]).
