#!/usr/bin/env escript
-mode(compile).
main([Reference,Actual,Lane]) ->
    {Config,Otp,Errors,Actions}=read(Reference),
    {Config,Observed,Guest,Reply}=read(Actual),
    16=length(Actions), 52=length(Errors), 52=length(Guest),
    exact(actions,Actions,Reply),
    Roots=read(Reference++".roots"),
    52=length(Roots),
    lists:foreach(fun({{Phase,Arg,{error,badarg,Stack}},{P,K,Direct,Caller},Row}) ->
        exact(argument,{Phase,Arg},{P,K}),
        [Native={erlang,statistics,[Arg],[{error_info,#{module:=erl_erts_errors}}]},
         Wrapper={statistics_protocol,sample,1,[{file,_},{line,4}]}|_]=Stack,
        exact({direct,Arg},{error,badarg,[Native]},Direct),
        exact({caller,Arg},{error,badarg,[Native,Wrapper]},Caller),
        Expected=case lists:prefix("strict",Lane) of true->Direct;false->Caller end,
        exact({invalid,Phase,Arg},{Phase,Arg,Expected},Row)
    end,lists:zip3(Errors,Roots,Guest)),
    Original=validate(otp,Otp,Config),
    Local=validate(managed,Observed,Config),
    Missing=Original--Local, Extra=Local--Original,
    io:format("ok ~s stable=68 dynamic_samples=180 selectors=20 phases=9 config=~w~n",
        [Lane,Config]),
    io:format("participants otp=~w observed=~w missing=~w extra=~w~n",
        [Original,Local,Missing,Extra]),
    io:format("participant_identity_equal=~w~n",[Original=:=Local]).

read(Path) ->
    {ok,Bytes}=file:read_file(Path),
    binary_to_term(Bytes).

exact(_,A,A)->ok;
exact(K,Expected,Observed)->error({difference,K,Expected,Observed}).

keys() ->
    [active_tasks,active_tasks_all,context_switches,exact_reductions,garbage_collection,io,
     microstate_accounting,reductions,run_queue,run_queue_lengths,run_queue_lengths_all,
     run_queues,runtime,scheduler_wall_time,scheduler_wall_time_all,total_active_tasks,
     total_active_tasks_all,total_run_queue_lengths,total_run_queue_lengths_all,wall_clock].

positive(N) -> true=is_integer(N) andalso N>0.
counter(N) -> true=is_integer(N) andalso N>=0.

validate(Lane,Samples,{Normal,Cpu,Io}) ->
    [initial,idle_reset,enabled,work,enabled_reset,offline,restored,disabled,final_reset]=
        [P||{P,_}<-Samples],
    Expected=lists:sort([{scheduler,S}||S<-lists:seq(1,Normal)]++
        [{dirty_cpu_scheduler,S}||S<-lists:seq(1,Cpu)]++
        [{dirty_io_scheduler,S}||S<-lists:seq(1,Io)]),
    {_,Ids}=lists:foldl(fun({Phase,Rows},{Previous,Membership})->
        exact({keys,Lane,Phase},keys(),[K||{K,_}<-Rows]),
        M=maps:from_list(Rows),20=map_size(M),
        lists:foreach(fun(Key)->
            try validate_read(Key,Phase,M,Previous,{Normal,Cpu,Io})
            catch C:E:S->erlang:raise(C,{Lane,Phase,Key,E,maps:get(Key,M)},S) end
        end,keys()),
        Records=maps:get(microstate_accounting,M),
        Current=lists:sort([worker(R,Phase)||R<-Records]),
        exact({unique,Lane,Phase},Current,lists:usort(Current)),
        exact({mandatory_workers,Lane,Phase},[],Expected--Current),
        case Membership of []->ok;_->exact({stable_workers,Lane,Phase},Membership,Current) end,
        case {Lane,Phase} of
            {otp,initial}->exact(otp_participants,lists:sort([{async,0},{poll,0},{aux,1}|Expected]),Current);
            _->ok
        end,
        {M,Current}
    end,{#{},[]},Samples),
    Initial=maps:from_list(element(2,hd(Samples))),
    Enabled=maps:from_list(element(2,lists:nth(3,Samples))),
    Work=maps:from_list(element(2,lists:nth(4,Samples))),
    Final=maps:from_list(element(2,lists:last(Samples))),
    {G0,_,0}=maps:get(garbage_collection,Enabled),
    {G1,_,0}=maps:get(garbage_collection,Work),
    true=G1>G0,
    lists:foreach(fun(K)->
        {X,_}=maps:get(K,Initial),{Y,_}=maps:get(K,Final),
        (Y>X) orelse error({no_progress,Lane,K,X,Y})
    end,[context_switches,wall_clock]),
    lists:foreach(fun(K)->
        {X,_}=maps:get(K,Enabled),{Y,_}=maps:get(K,Work),
        (Y>X) orelse error({no_progress,Lane,K,X,Y})
    end,[reductions,exact_reductions]),
    Ids.

worker(#{type:=Type,id:=Id,counters:=Stats}=Record,Phase) ->
    3=map_size(Record),true=is_atom(Type),counter(Id),
    [aux,check_io,emulator,gc,other,port,sleep]=lists:sort(maps:keys(Stats)),
    lists:foreach(fun counter/1,maps:values(Stats)),
    case Phase of
        initial->0=lists:sum(maps:values(Stats));
        idle_reset->0=lists:sum(maps:values(Stats));
        final_reset->0=lists:sum(maps:values(Stats));
        _->ok
    end,
    {Type,Id}.

validate_read(Key,Phase,M,Prev,{Normal,Cpu,Io}) ->
    Value=maps:get(Key,M),
    Prior=maps:get(Key,Prev,undefined),
    case Key of
        context_switches ->
            {N,0}=Value, counter(N),
            case Prior of undefined->ok; {Before,0}->true=N>=Before end;
        garbage_collection ->
            {N,W,0}=Value, counter(N),counter(W),
            case Prior of undefined->ok; {N0,W0,0}->true=N>=N0 andalso W>=W0 end;
        io ->
            case lists:member(Phase,[initial,idle_reset,enabled]) of
                true->{{input,0},{output,0}}=Value;
                false->{{input,13},{output,13}}=Value
            end;
        K when K=:=wall_clock; K=:=runtime; K=:=exact_reductions; K=:=reductions ->
            {Total,Delta}=Value,counter(Total),counter(Delta),
            case Prior of undefined->true=Delta=<Total;{Last,_}->Delta=Total-Last end;
        K when K=:=run_queue; K=:=total_run_queue_lengths;K=:=total_run_queue_lengths_all ->
            counter(Value);
        K when K=:=total_active_tasks; K=:=total_active_tasks_all ->
            positive(Value);
        run_queues -> vector(tuple_to_list(Value),Normal+2,false);
        active_tasks -> vector(Value,Normal+1,true);
        active_tasks_all -> vector(Value,Normal+2,true);
        run_queue_lengths -> vector(Value,Normal+1,false);
        run_queue_lengths_all -> vector(Value,Normal+2,false);
        K when K=:=scheduler_wall_time; K=:=scheduler_wall_time_all ->
            case lists:member(Phase,[initial,idle_reset,disabled,final_reset]) of
                true->undefined=Value;
                false->
                    Expected=Normal+Cpu+case K of scheduler_wall_time->0;scheduler_wall_time_all->Io end,
                    exact({ids,K},lists:seq(1,Expected),lists:sort([Id||{Id,_,_}<-Value])),
                    lists:foreach(fun({Id,Active,Total})->
                        counter(Active),counter(Total),true=Active=<Total,
                        case Prior of undefined->ok;_->
                            {Id,A0,T0}=lists:keyfind(Id,1,Prior),
                            true=Active>=A0 andalso Total>=T0
                        end
                    end,Value)
            end;
        microstate_accounting ->
            case Phase of
                work->positive(lists:sum([lists:sum(maps:values(C))||#{counters:=C}<-Value]));
                _->ok
            end,
            case lists:member(Phase,[work,offline,restored,disabled]) of
                false->ok;
                true->
                    Table=maps:from_list([{{T,I},C}||#{type:=T,id:=I,counters:=C}<-Prior]),
                    lists:foreach(fun(#{type:=T,id:=I,counters:=C})->
                        Last=maps:get({T,I},Table),
                        true=lists:all(fun({K,N})->N>=maps:get(K,Last) end,maps:to_list(C))
                    end,Value)
            end
    end.

vector(List,Length,Active)->
    Length=length(List),lists:foreach(fun counter/1,List),
    case Active of true->positive(lists:sum(List));false->ok end.
