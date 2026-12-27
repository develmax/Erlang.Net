#!/usr/bin/env escript
-mode(compile).
-define(DIRTY,dirty_cpu_schedulers_online).
-define(NORMAL,schedulers_online).

main([Dir,Output]) ->
    {module,scheduler_protocol} = code:load_abs(filename:join(Dir,"scheduler_protocol")),
    Start = {Normal,Normal,Dirty,Dirty,_Io} = state(),
    Table = [{?DIRTY,V} || V <- [0,-1,-(1 bsl 59),1 bsl 59,true,[],1.0,{1},Dirty+1,
                                   1,1,Dirty,Dirty,1,Dirty]] ++
        [{?NORMAL,Normal},{?NORMAL,1},{?DIRTY,2},{?DIRTY,1},{?NORMAL,Normal},
         {?DIRTY,Dirty},{?NORMAL,Normal},{?DIRTY,Dirty},{?NORMAL,0},{?NORMAL,Normal+1},
         {?NORMAL,min(Normal,2)},{?DIRTY,Dirty},{?NORMAL,Normal},{?DIRTY,Dirty}],
    Rows = [row(Key,Value) || {Key,Value} <- Table],
    Start = state(),
    false = erlang:system_flag(scheduler_wall_time,true),
    false = erlang:system_flag(microstate_accounting,true),
    Before = statistics_profile(),
    Dirty = scheduler_protocol:set(?DIRTY,1),
    settle(1,5000),
    Parked = statistics_profile(),
    1 = scheduler_protocol:set(?DIRTY,Dirty),
    settle(Dirty,5000),
    After = statistics_profile(),
    true = erlang:system_flag(microstate_accounting,false),
    true = erlang:system_flag(scheduler_wall_time,false),
    Start = state(),
    true = Before =:= Parked andalso Parked =:= After,
    ok = file:write_file(Output,term_to_binary({Start,Rows,Before})),
    io:format("ok oracle profile=~p transitions=~p~n",[Start,length(Rows)]).

state() ->
    list_to_tuple([scheduler_protocol:info(K) || K <-
        [schedulers,?NORMAL,dirty_cpu_schedulers,?DIRTY,dirty_io_schedulers]]).

row(Key,Value) ->
    {N,O,D,C,_} = state(),
    Result = try scheduler_protocol:set(Key,Value) of
        Previous ->
            Target = case Key of
                ?DIRTY -> C = Previous, Value;
                ?NORMAL ->
                    O = Previous,
                    max(1,C*(Value*(D*100 div N) div O) div 100)
            end,
            settle(Target,5000),
            {return,Previous}
    catch error:badarg:Stack ->
        {error,badarg,[Entry || {erlang,system_flag,_,_}=Entry <- Stack]}
    end,
    {Key,Value,Result,state()}.

settle(Target,0) -> error({did_not_settle,Target,state()});
settle(Target,Remaining) ->
    case scheduler_protocol:info(?DIRTY) of
        Target -> ok;
        _ -> receive after 1 -> settle(Target,Remaining-1) end
    end.

statistics_profile() ->
    Micro = erlang:statistics(microstate_accounting),
    Ids = fun(Type) ->
        lists:sort([Id || #{type:=T,id:=Id} <- Micro, T =:= Type])
    end,
    {wall_ids(scheduler_wall_time),wall_ids(scheduler_wall_time_all),
     Ids(dirty_cpu_scheduler),Ids(dirty_io_scheduler),
     length(erlang:statistics(run_queue_lengths_all))}.

wall_ids(Name) ->
    lists:sort([begin true = A >= 0 andalso T >= A, Id end ||
                   {Id,A,T} <- erlang:statistics(Name)]).
