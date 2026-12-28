%% Cut admission at each side of a fresh list-insertion budget.
-module(ets_insert_budget).
-export([run/1,worker/3]).

run(Mode) -> cases(Mode,[0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,23,24,25,31,32,33,63,64,65],[]).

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
rows(N,bag,Acc) -> rows(N-1,bag,[{same,N}|Acc]);
rows(N,Kind,Acc) -> rows(N-1,Kind,[{N,7}|Acc]).

worker(Parent,Mode,N) ->
    Kind=case Mode of tree -> ordered_set; bag -> bag; _ -> set end,
    T=ets:new(t,[Kind]),
    Data=rows(N,Kind,[]),
    Bad1=rows(N,Kind,[bad]),
    Bad2=rows(N,Kind,bad),
    Ops=case Mode of
        bad_arg -> [bad_object,bad_list,bad_insert_new,bad_improper_new];
        blocked -> [late,early];
        bag -> [add,again,existing,new_key,oldest,newest,fresh];
        _ -> [add,again,first_new,blocked]
    end,
    Pads=case Mode of
        set -> [{base,0}];
        bad_arg -> [{base,0}];
        _ -> [{base,0},{p0,3999},{p1,3998},{p2,3997},{p3,3996},{p4,3995},{p5,3994},{p6,3993},{p7,3992},{p8,3991},{p9,3990},{p16,3983}]
    end,
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Result=measure(Ops,T,{Data,Bad1,Bad2},N,Pads,[]),
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    true=ets:delete(T),
    Parent ! {self(),{N,Result}}.

measure([],_,_,_,_,Acc) -> Acc;
measure([Op|Ops],T,Rows,N,Pads,Acc) ->
    More=measure_one(Pads,Op,T,Rows,N,Acc),
    measure(Ops,T,Rows,N,Pads,More).

measure_one([],_,_,_,_,Acc) -> Acc;
measure_one([{Tag,Pad}|Pads],Op,T,{Data,Bad1,Bad2}=Rows,N,Acc) ->
    ets:internal_delete_all(T,undefined),
    true=case Op of
        again -> ets:insert(T,Data);
        blocked -> ets:insert(T,Data);
        existing -> ets:insert(T,Data);
        oldest -> ets:insert(T,Data);
        newest -> ets:insert(T,Data);
        fresh -> ets:insert(T,Data);
        late -> ets:insert(T,{N,8});
        early -> ets:insert(T,{1,8});
        _ -> true
    end,
    true=erlang:bump_reductions(4000),
    true=erlang:bump_reductions(Pad),
    {reductions,A}=process_info(self(),reductions),
    Result=try
        case Op of
            add -> ets:insert(T,Data);
            again -> ets:insert(T,Data);
            first_new -> ets:insert_new(T,Data);
            blocked -> ets:insert_new(T,Data);
            early -> ets:insert_new(T,Data);
            late -> ets:insert_new(T,Data);
            existing -> ets:insert_new(T,Data);
            new_key -> ets:insert_new(T,Data);
            oldest -> ets:insert(T,{same,1});
            newest -> ets:insert(T,[{same,N}]);
            fresh -> ets:insert(T,{same,-1});
            bad_object -> ets:insert(T,Bad1);
            bad_list -> ets:insert(T,Bad2);
            bad_insert_new -> ets:insert_new(T,Bad1);
            bad_improper_new -> ets:insert_new(T,Bad2)
        end
    catch error:badarg -> badarg end,
    {reductions,B}=process_info(self(),reductions),
    Size=ets:info(T,size),
    measure_one(Pads,Op,T,Rows,N,[{{Op,Tag},B-A,{Result,Size}}|Acc]).
