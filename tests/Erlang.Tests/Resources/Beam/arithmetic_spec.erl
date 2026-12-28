%% Scan copied match-spec results and temporary results independently.
-module(arithmetic_spec).
-export([run/1,worker/4]).

run(Mode) ->
    cases(Mode,[{5,2},{large(15),3},{large(16),large(15)},{large(64),large(16)}],0,[]).

large(N) -> (1 bsl (64*N-1)) + 13.
operations(test) ->
    [base,table_guard,table_failed,table_body,table_both,table_twice,trace_guard,trace_failed,trace_body,trace_both];
operations(compiled) -> [base,compiled_empty,compiled_guard,compiled_body,compiled_both];
operations(_) ->
    [base,select_guard,select_body,select_both,reverse_body,select_chunk,select_cont,
     reverse_chunk,reverse_cont,select_count,select_delete,select_replace].

cases(_,[],_,Acc) -> Acc;
cases(Mode,[Inputs|Rest],N,Acc) ->
    {Pid,Mon} = spawn_opt(?MODULE,worker,[self(),N,Inputs,Mode],
                          [monitor,{min_heap_size,17731}]),
    Row = receive
              {Pid,Answer} -> Answer;
              {'DOWN',Mon,process,Pid,Reason} -> error({N,Reason})
          after 15000 -> error({deadline,N}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 15000 -> error({no_exit,N}) end,
    cases(Mode,Rest,N+1,[Row|Acc]).

worker(Parent,N,{A,B},Mode) ->
    {heap_size,17731}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Product={'*','$1',B},
    Guard={'>',Product,0},
    False={'<',Product,0},
    Table={'$1',[],[Product]},
    T=[Table], G=[{'$1',[Guard],[ok]}], Both=[{'$1',[Guard],[Product]}],
    Setup=case Mode of
        test -> {T,G,Both,Product,Guard,False};
        compiled ->
            {ets:match_spec_compile(T),ets:match_spec_compile(G),ets:match_spec_compile(Both)};
        _ ->
            Tid=ets:new(work,[Mode]),
            true=ets:insert(Tid,[{1,A},{2,A},{3,A}]),
            Spec=[{{'_','$1'},[],[Product]}],
            {[_],Cont}=ets:select(Tid,Spec,1),
            {[_],Reverse}=ets:select_reverse(Tid,Spec,1),
            {Tid,Spec,Cont,Reverse,Guard,Product,False}
    end,
    Rows=measure(operations(Mode),A,B,Setup,[]),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    {heap_size,17731}=process_info(self(),heap_size),
    case Mode of test -> ok; compiled -> ok; _ -> true=ets:delete(element(1,Setup)) end,
    Parent ! {self(),{N,Rows}}.

measure([],_,_,_,Acc) -> Acc;
measure([Op|Ops],A,B,Setup,Acc) ->
    {reductions,Start}=process_info(self(),reductions),
    Value = case Op of
        base -> A;
        table_guard -> erlang:match_spec_test(A,element(2,Setup),table);
        table_failed -> erlang:match_spec_test(A,[{'$1',[element(6,Setup)],[element(4,Setup)]}],table);
        table_body -> erlang:match_spec_test(A,element(1,Setup),table);
        table_both -> erlang:match_spec_test(A,element(3,Setup),table);
        table_twice -> erlang:match_spec_test(A,[{'$1',[],[element(4,Setup),element(4,Setup)]}],table);
        trace_guard -> erlang:match_spec_test([A],[{['$1'],[element(5,Setup)],[{message,ok}]}],trace);
        trace_failed -> erlang:match_spec_test([A],[{['$1'],[element(6,Setup)],[{message,element(4,Setup)}]}],trace);
        trace_body -> erlang:match_spec_test([A],[{['$1'],[],[{message,element(4,Setup)}]}],trace);
        trace_both -> erlang:match_spec_test([A],[{['$1'],[element(5,Setup)],[{message,element(4,Setup)}]}],trace);
        compiled_empty -> ets:match_spec_run_r([],element(1,Setup),[]);
        compiled_body -> ets:match_spec_run_r([A,A],element(1,Setup),[]);
        compiled_guard -> ets:match_spec_run_r([A,A],element(2,Setup),[]);
        compiled_both -> ets:match_spec_run_r([A,A],element(3,Setup),[]);
        select_guard -> ets:select(element(1,Setup),[{{'_','$1'},[element(5,Setup)],[ok]}]);
        select_body -> ets:select(element(1,Setup),element(2,Setup));
        select_both -> ets:select(element(1,Setup),[{{'_','$1'},[element(5,Setup)],[element(6,Setup)]}]);
        reverse_body -> ets:select_reverse(element(1,Setup),element(2,Setup));
        select_chunk -> element(1,ets:select(element(1,Setup),element(2,Setup),1));
        select_cont -> element(1,ets:select(element(3,Setup)));
        reverse_chunk -> element(1,ets:select_reverse(element(1,Setup),element(2,Setup),1));
        reverse_cont -> element(1,ets:select_reverse(element(4,Setup)));
        select_count -> ets:select_count(element(1,Setup),[{{'_','$1'},[],[element(5,Setup)]}]);
        select_delete -> ets:select_delete(element(1,Setup),[{{'_','$1'},[],[element(7,Setup)]}]);
        select_replace -> ets:select_replace(element(1,Setup),[{{'$2','$1'},[],[{{'$2',element(6,Setup)}}]}])
    end,
    {reductions,Stop}=process_info(self(),reductions),
    measure(Ops,A,B,Setup,[{Op,Stop-Start,Value}|Acc]).
