%% Public wrappers with real list dependencies and strict malformed-tail control.
-module(ets_matchspec).
-export([run/1,worker/3]).

run(short) -> cases([0,1,2,3,4,5,6,7,8,9,10,11,19,20,21,39,40,41,99],0,[]);
run(saturation) -> cases([0,1,2,3,4,5,6,7,8,9,10,11,19,20,21,39,40,41,99],3994,[]);
run(traps) -> cases([3999,4000,4001],0,[]).

cases([],_,Acc) -> Acc;
cases([N|Ns],Pad,Acc) ->
    {Pid,Mon}=spawn_opt(?MODULE,worker,[self(),N,Pad],[monitor,{min_heap_size,514229}]),
    Row=receive
        {Pid,Answer} -> Answer;
        {'DOWN',Mon,process,Pid,Reason} -> error({N,Reason})
    after 15000 -> error({deadline,N}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 15000 -> error({no_exit,N}) end,
    cases(Ns,Pad,[Row|Acc]).

rows(0,Acc) -> Acc;
rows(N,Acc) -> rows(N-1,[N|Acc]).

worker(Parent,N,Pad) ->
    Raw=rows(N,[]),
    Bad=rows(N,bad),
    Accept=ets:match_spec_compile([{'_',[],['$_']}]),
    Reject=ets:match_spec_compile([{'_',[false],[true]}]),
    Ops=[base,reverse,reverse2,run,run_r,reject,reject_r,bad,bad_r,invalid,invalid_r],
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Result=measure(Ops,{Raw,Bad,Accept,Reject},Pad,[]),
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Parent ! {self(),{N,Result}}.

measure([],_,_,Acc) -> Acc;
measure([Op|Ops],{Raw,Bad,A,R}=Data,Pad,Acc) ->
    true=erlang:bump_reductions(4000),
    true=erlang:bump_reductions(Pad),
    {reductions,Before}=process_info(self(),reductions),
    Result=try
        case Op of
            base -> ok;
            reverse -> lists:reverse(Raw);
            reverse2 -> lists:reverse(Raw,[]);
            run -> ets:match_spec_run(Raw,A);
            run_r -> ets:match_spec_run_r(Raw,A,[]);
            reject -> ets:match_spec_run(Raw,R);
            reject_r -> ets:match_spec_run_r(Raw,R,[]);
            bad -> ets:match_spec_run(Bad,A);
            bad_r -> ets:match_spec_run_r(Bad,A,[]);
            invalid -> ets:match_spec_run(Raw,bad);
            invalid_r -> ets:match_spec_run_r(Raw,bad,[])
        end
    catch error:badarg -> badarg end,
    {reductions,After}=process_info(self(),reductions),
    measure(Ops,Data,Pad,[{Op,After-Before,Result}|Acc]).
