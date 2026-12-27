-module(clock_protocol).
-export([run/0,invalid/1]).

run() ->
    Before = state(),
    {_,Stage} = Before,
    Wrong = [wrong,undefined,true,false,0,-1,1 bsl 128,1.0,[],[bad|end_of_list],{finalize},#{},<<"finalize">>,"finalize"],
    Failures = [{Value,invalid(Value),state()} || Value <- Wrong],
    First = monitor(time_offset,clock_service),
    Second = monitor(time_offset,clock_service,[{tag,{custom,"clock"}}]),
    Priority = monitor(time_offset,clock_service,[priority]),
    Alias = monitor(time_offset,clock_service,[{alias,reply_demonitor}]),
    Explicit = monitor(time_offset,clock_service,[{alias,explicit_unalias}]),
    Automatic = monitor(time_offset,clock_service,[{alias,demonitor}]),
    Live = process_info(self(),[monitors,priority_messages]),
    Stage = erlang:system_flag(time_offset,finalize),
    After = {_,Final} = state(),
    Offset = erlang:time_offset(),
    Final = erlang:system_flag(time_offset,finalize),
    Signals = case Stage of
        preliminary ->
            final = Final,
            await_messages(6,5000),
            [take(Priority,'CHANGE',Offset), take(First,'CHANGE',Offset),
             take(Second,{custom,"clock"},Offset), take(Alias,'CHANGE',Offset),
             take(Explicit,'CHANGE',Offset),take(Automatic,'CHANGE',Offset)];
        _ -> []
    end,
    Live = process_info(self(),[monitors,priority_messages]),
    [active = try_alias(Ref) || Ref <- [Alias,Explicit,Automatic,Explicit,Automatic]],
    true = unalias(Explicit),
    true = demonitor(Automatic,[flush,info]),
    false = demonitor(Alias,[flush,info]),
    [inactive = try_alias(Ref) || Ref <- [Alias,Explicit,Automatic]],
    [true = demonitor(Ref,[flush,info]) || Ref <- [First,Second,Priority,Explicit]],
    {message_queue_len,0} = process_info(self(),message_queue_len),
    Clean = process_info(self(),[monitors,priority_messages]),
    true = time_consistent(Offset),
    Parent = self(),
    Child = spawn(fun() -> Parent ! {self(),state(),erlang:time_offset()} end),
    receive {Child,After,Offset} -> ok after 5000 -> error(child_timeout) end,
    {Before,Failures,Live,Stage,After,Final,Signals,Clean}.

state() -> {erlang:system_info(time_warp_mode),erlang:system_info(time_offset)}.

try_alias(Alias) ->
    Ref = make_ref(),
    Alias ! Ref,
    receive Ref -> active after 0 -> inactive end.

invalid(Value) ->
    try erlang:system_flag(time_offset,Value) of
        Other -> error({unexpected,Value,Other})
    catch
        error:badarg:Stack ->
            {error,badarg,[Frame || {erlang,system_flag,_,_}=Frame <- Stack]}
    end.

await_messages(_,0) -> error(waiting_for_change);
await_messages(N,Tries) ->
    case process_info(self(),message_queue_len) of
        {message_queue_len,N} -> ok;
        _ -> receive after 1 -> await_messages(N,Tries-1) end
    end.

take(Ref,Tag,Offset) ->
    receive
        {Tag,Ref,time_offset,clock_service,Offset} -> Tag
    after 5000 -> error({missing,Tag})
    end.

time_consistent(Offset) ->
    T0 = erlang:monotonic_time(),
    S = erlang:system_time(),
    T1 = erlang:monotonic_time(),
    T0 + Offset =< S andalso S =< T1 + Offset + 1.
