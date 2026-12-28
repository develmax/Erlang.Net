%% Measure complete VM calls over bounded and unbounded ETS scans.
-module(arithmetic_limits).
-export([run/1,worker/4]).

run(Mode) ->
    Counts = case Mode of
        compiled_stress -> [3999,4000,4001];
        hash_stress -> [999,1000,1001,1024,2001];
        tree_stress -> [999,1000,1001,1024,2001];
        _ -> [0,1,2,3,9,10,11,19,20,21]
    end,
    cases(Mode,Counts,0,[]).

operations(compiled) -> [base,compiled_body,compiled_guard];
operations(compiled_stress) -> operations(compiled);
operations(hash_stress) -> [base,select_count,select_reject,select_one_k,select_all,replace_reject,select_replace];
operations(tree_stress) -> operations(hash_stress);
operations(_) ->
    [base,select_body,select_reject,select_bound,select_absent,reverse_body,
     select_chunk,select_ten,select_eleven,reverse_eleven,select_oversized,
     select_chunk_bound,select_chunk_reject,select_count,count_bound,count_absent,
     select_replace,replace_bound,replace_reject,internal_reject,wrapper_reject,
     internal_bound,internal_delete,wrapper_empty].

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

rows(0,Acc) -> Acc;
rows(N,Acc) -> rows(N-1,[{N,7}|Acc]).

worker(Parent,N,Count,Mode) ->
    Accept=[{{'_','_'},[],[true]}],
    Reject=[{{'_','_'},[],[false]}],
    Bound=[{{1,'_'},[],[true]}],
    Missing=[{{-1,'_'},[],[true]}],
    Replace=[{{'$1','$2'},[],[{{'$1','$2'}}]}],
    ReplaceOne=[{{1,'$1'},[],[{{1,'$1'}}]}],
    ReplaceNone=[{{'$1','$2'},[false],[{{'$1','$2'}}]}],
    Rows=rows(Count,[]),
    Handle=case Mode of
        T when T=:=compiled; T=:=compiled_stress ->
            {Rows,ets:match_spec_compile(Accept),ets:match_spec_compile([{{'_','_'},[false],[true]}])};
        _ ->
            Kind=case Mode of hash_stress -> set; tree_stress -> ordered_set; _ -> Mode end,
            Tid=ets:new(work,[Kind]),
            true=ets:insert(Tid,Rows),
            Tid
    end,
    {heap_size,Size}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Result=measure(operations(Mode),Handle,{Accept,Reject,Bound,Missing,Replace,ReplaceOne,ReplaceNone},[]),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    {heap_size,Size}=process_info(self(),heap_size),
    case Mode of compiled -> ok; compiled_stress -> ok; _ -> true=ets:delete(Handle) end,
    Parent ! {self(),{N,Result}}.

measure([],_,_,Acc) -> Acc;
measure([Op|Ops],T,{A,R,B,M,All,One,None}=Data,Acc) ->
    true=erlang:bump_reductions(4000),
    {reductions,Start}=process_info(self(),reductions),
    Raw = case Op of
        base -> ok;
        compiled_body -> ets:match_spec_run_r(element(1,T),element(2,T),[]);
        compiled_guard -> ets:match_spec_run_r(element(1,T),element(3,T),[]);
        select_body -> ets:select(T,A);
        select_reject -> ets:select(T,R);
        select_bound -> ets:select(T,B);
        select_absent -> ets:select(T,M);
        reverse_body -> ets:select_reverse(T,A);
        select_chunk -> ets:select(T,A,1);
        select_one_k -> ets:select(T,A,1000);
        select_all -> ets:select(T,A,3000);
        select_ten -> ets:select(T,A,10);
        select_eleven -> ets:select(T,A,11);
        reverse_eleven -> ets:select_reverse(T,A,11);
        select_oversized -> ets:select(T,A,100);
        select_chunk_bound -> ets:select(T,B,1);
        select_chunk_reject -> ets:select(T,R,1);
        select_count -> ets:select_count(T,A);
        count_bound -> ets:select_count(T,B);
        count_absent -> ets:select_count(T,M);
        select_replace -> ets:select_replace(T,All);
        replace_bound -> ets:select_replace(T,One);
        replace_reject -> ets:select_replace(T,None);
        internal_reject -> ets:internal_select_delete(T,R);
        wrapper_reject -> ets:select_delete(T,R);
        internal_bound -> ets:internal_select_delete(T,B);
        internal_delete -> ets:internal_select_delete(T,A);
        wrapper_empty -> ets:select_delete(T,R)
    end,
    {reductions,Stop}=process_info(self(),reductions),
    Value=case Raw of {Chunk,_} -> Chunk; Other -> Other end,
    measure(Ops,T,Data,[{Op,Stop-Start,Value}|Acc]).
