%% OTP 29.2.1. Compile with erlc +deterministic.
%% Keep results and work in the same observation. Ignore cursor identities.
-module(ets_budget).
-export([run/1,worker/3]).

run(hash) -> cases(hash, [0,1,3,7,8,16,33,1001], []);
run(tree) -> cases(tree, [0,1,3,7,8,11,33,999,1000,1001,2001], []);
run(bag) -> cases(bag, [0,1,3,7,8,9,16,33], []);
run(compiled) -> cases(compiled, [0,1,11,3999,4000,4001], []);
run(segments) -> cases(segments, [256,257,2310], []).

cases(_, [], Acc) -> Acc;
cases(Mode, [N|Ns], Acc) ->
    {Pid,Mon} = spawn_opt(?MODULE, worker, [self(),Mode,N],
                          [monitor,{min_heap_size,196650}]),
    Row = receive
              {Pid,Answer} -> Answer;
              {'DOWN',Mon,process,Pid,Reason} -> error({N,Reason})
          after 15000 -> error({deadline,N}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok
    after 15000 -> error({no_exit,N}) end,
    cases(Mode, Ns, [Row|Acc]).

rows(0, _, Acc) -> Acc;
rows(N, bag, Acc) -> rows(N-1, bag, [{same,N}|Acc]);
rows(N, Mode, Acc) -> rows(N-1, Mode, [{N,7}|Acc]).

operations(compiled, _) -> [base,run_reject,bad_run];
operations(segments, _) -> [base,fill,fix,wipe,unfix,add,drop,reset];
operations(_, N) when N > 100 ->
    [base,fill,count,reject,select_delete,replace,reset];
operations(_, _) ->
    [base,fill,fill_again,blocked,invalid,objects,first,resume,reverse,second,
     multiple,one,missing,count,replace,match_delete,erase,new,clear].

worker(Parent, Mode, N) ->
    Kind = case Mode of tree -> ordered_set; bag -> bag; _ -> set end,
    T = ets:new(work, [Kind]),
    Values = rows(N, Mode, []),
    Bad = rows(N, Mode, bad),
    Program = ets:match_spec_compile([{'_',[false],[true]}]),
    {heap_size,H} = process_info(self(),heap_size),
    {garbage_collection,GC} = process_info(self(),garbage_collection),
    Data = {T,Mode,Values,Bad,Program},
    Result = measure(operations(Mode,N), Data, '$end_of_table', []),
    {heap_size,H} = process_info(self(),heap_size),
    {garbage_collection,GC} = process_info(self(),garbage_collection),
    true = ets:delete(T),
    Parent ! {self(),{N,Result}}.

measure([], _, _, Acc) -> Acc;
measure([Op|Ops], {T,Mode,Values,Bad,Program}=Data, Cursor, Acc) ->
    Pad = case Op of
              fill when Mode =:= bag -> 3993;
              fill_again -> 3995;
              blocked -> 3996;
              new -> 3994;
              _ -> 0
          end,
    true = erlang:bump_reductions(4000),
    true = erlang:bump_reductions(Pad),
    {reductions,Before} = process_info(self(),reductions),
    Response = try
        case Op of
            base -> ok;
            fill -> ets:insert(T, Values);
            fill_again -> ets:insert(T, Values);
            blocked -> ets:insert_new(T, Values);
            invalid -> ets:insert(T, Bad);
            new -> ets:insert_new(T, Values);
            objects -> ets:tab2list(T);
            first -> ets:match_object(T, '_', 2);
            resume -> ets:match_object(Cursor);
            reverse -> ets:select_reverse(T, [{'_',[],['$_']}], 10);
            second -> ets:select_reverse(Cursor);
            multiple -> ets:select(T, [{{2,'_'},[],['$_']},{{5,'_'},[],['$_']}]);
            one -> ets:select_count(T, [{{3,'_'},[],[true]}]);
            missing -> ets:select(T, [{{-1,'_'},[],['$_']}]);
            count -> ets:select_count(T, [{'_',[],[true]}]);
            reject -> ets:select(T, [{'_',[false],[true]}]);
            replace -> ets:select_replace(T, [{{'$1','$2'},[],[{{'$1','$2'}}]}]);
            select_delete -> ets:select_delete(T, [{'_',[false],[true]}]);
            match_delete -> ets:match_delete(T, {2,'_'});
            erase -> ets:internal_select_delete(T, [{'_',[],[true]}]);
            clear -> ets:select_delete(T, [{'_',[],[true]}]);
            fix -> ets:safe_fixtable(T, true);
            wipe -> ets:internal_delete_all(T, undefined);
            unfix -> ets:safe_fixtable(T, false);
            add -> ets:insert(T, {-1,7});
            drop -> ets:delete(T, -1);
            reset -> ets:delete_all_objects(T);
            run_reject -> ets:match_spec_run_r(Values, Program, []);
            bad_run -> ets:match_spec_run_r(Bad, Program, [])
        end
    catch error:badarg -> badarg end,
    {reductions,After} = process_info(self(),reductions),
    {Result,Next} = case Response of
                        {List,More} -> {{List,More =:= '$end_of_table'},More};
                        Other -> {Other,'$end_of_table'}
                    end,
    Buckets = case Mode of
                  segments -> element(1,ets:info(T,stats));
                  _ -> undefined
              end,
    Observed = {Result,ets:info(T,size),Buckets},
    measure(Ops, Data, Next, [{Op,After-Before,Observed}|Acc]).
