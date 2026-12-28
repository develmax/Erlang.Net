%% OTP 29.2.1. Compile with erlc +deterministic.
%% An accepted match can exhaust the current slice before the tail reverse.
-module(ets_reverse_slice).
-export([run/1,worker/3]).

run(single) -> cases(single,[8],[]);
run(Mode) -> cases(Mode,[0,1,2,3,4,5,7,8,9,39,40,41,59,60,61,62,63,79,80,81,119,120,121],[]).

cases(_,[],Acc) -> Acc;
cases(Mode,[N|Ns],Acc) ->
    {Pid,Mon}=spawn_opt(?MODULE,worker,[self(),Mode,N],[monitor,{min_heap_size,28690}]),
    Row=receive
        {Pid,Answer} -> Answer;
        {'DOWN',Mon,process,Pid,Reason} -> error({N,Reason})
    after 5000 -> error({deadline,N}) end,
    receive {'DOWN',Mon,process,Pid,normal} -> ok after 5000 -> error({no_exit,N}) end,
    cases(Mode,Ns,[Row|Acc]).

rows(0,Acc) -> Acc;
rows(N,Acc) -> rows(N-1,[N|Acc]).

worker(Parent,Mode,N) ->
    Data=rows(N,[]),
    Bad=rows(N,improper),
    Program=ets:match_spec_compile([{'_',[],['$_']}]),
    Reject=ets:match_spec_compile([{'_',[false],[true]}]),
    Ops=case Mode of
        single -> [run];
        error -> [bad_list,bad_tail,bad_prog,bad_data];
        _ -> [base,reverse,reverse2,run,reject,raw]
    end,
    Pad=case Mode of
        short -> 0;
        budget -> 3996;
        error -> 3996;
        _ -> 3994
    end,
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Result=measure(Ops,{Data,Bad,Program,Reject},Pad,[]),
    {heap_size,H}=process_info(self(),heap_size),
    {garbage_collection,GC}=process_info(self(),garbage_collection),
    Parent ! {self(),{N,Result}}.

measure([],_,_,Acc) -> Acc;
measure([Op|Ops],{Data,Bad,Program,Reject}=Input,Pad,Acc) ->
    true=erlang:bump_reductions(4000),
    true=erlang:bump_reductions(Pad),
    {reductions,A}=process_info(self(),reductions),
    Result=try
        case Op of
            base -> ok;
            reverse -> lists:reverse(Data);
            reverse2 -> lists:reverse(Data,[tail]);
            run -> ets:match_spec_run(Data,Program);
            reject -> ets:match_spec_run(Data,Reject);
            raw -> ets:match_spec_run_r(Data,Program,[]);
            bad_list -> lists:reverse(Bad);
            bad_tail -> lists:reverse(Bad,[tail]);
            bad_prog -> ets:match_spec_run(Data,invalid);
            bad_data -> ets:match_spec_run(Bad,Program)
        end
    catch error:Reason -> Reason end,
    {reductions,B}=process_info(self(),reductions),
    measure(Ops,Input,Pad,[{Op,B-A,Result}|Acc]).
