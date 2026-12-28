-module(schedstats_protocol).
-export([run/0]).

run() ->
    N = erlang:system_info(schedulers_online),
    0 = process_flag(scheduler,1),
    1 = erlang:system_info(scheduler_id),
    normal = process_flag(priority,max),
    true = erlang:yield(),
    {Empty,Empty} = Initial = snapshot(),
    Invalid = [true,false,disabled,enabled,reset,undefined,1.0,0,-1,1 bsl 90,[],
               [enable|disable],{enable},#{},<<"enable">>,"enable",[clear]],
    Errors = [{V,invalid(V)} || V <- Invalid],
    Initial = snapshot(),
    true = flag(enable),
    true = flag(enable),
    true = flag(clear),
    {error,badarg,_} = invalid(reset),
    true = erlang:yield(),
    true = erlang:yield(),
    max = process_flag(priority,high),
    1 = process_flag(scheduler,N),
    N = erlang:system_info(scheduler_id),
    true = erlang:yield(),
    high = process_flag(priority,normal),
    true = erlang:yield(),
    normal = process_flag(priority,low),
    true = erlang:yield(),
    true = flag(disable),
    true = flag(disable),
    {First,First} = snapshot(),
    N = process_flag(scheduler,1),
    1 = erlang:system_info(scheduler_id),
    true = erlang:yield(),
    {First,Empty} = snapshot(),
    true = flag(enable),
    true = erlang:yield(),
    true = flag(disable),
    Second = snapshot(),
    1 = process_flag(scheduler,N),
    true = flag(enable),
    true = flag(clear),
    true = erlang:yield(),
    true = flag(disable),
    {Last,Last} = snapshot(),
    true = flag(clear),
    Initial = snapshot(),
    low = process_flag(priority,normal),
    N = process_flag(scheduler,0),
    {N,Empty,Errors,First,Second,Last}.

flag(Action) -> erlang:system_flag(scheduling_statistics,Action).

invalid(Action) ->
    try flag(Action) of
        Other -> error({unexpected,Action,Other})
    catch
        error:badarg:Stack ->
            {error,badarg,[F || {erlang,system_flag,_,_}=F <- Stack]}
    end.

snapshot() ->
    T = erlang:system_info(total_scheduling_statistics),
    T = erlang:system_info(total_scheduling_statistics),
    W = erlang:system_info(scheduling_statistics),
    [{process_max,0,0},{process_high,0,0},{process_normal,0,0},{process_low,0,0},{port,0,0}]
        = erlang:system_info(scheduling_statistics),
    T = erlang:system_info(total_scheduling_statistics),
    {T,W}.
