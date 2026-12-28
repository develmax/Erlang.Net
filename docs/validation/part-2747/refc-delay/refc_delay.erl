%% Separate diagnostic. This does not replace or change kernel_SUITE:refc/1.
-module(refc_delay).
-export([run/0]).

run() ->
    Tester = self(),
    Key = scheduler_wall_time,
    IsOn = fun() -> undefined =/= erlang:statistics(Key) end,
    false = erlang:system_flag(Key,false),
    {Owner,Ref} = spawn_monitor(fun() ->
        false = erlang:system_flag(Key,true),
        Tester ! ready,
        receive die -> ok end
    end),
    receive ready -> ok after 5000 -> error(owner_not_ready) end,
    true = IsOn(),
    true = erlang:system_flag(Key,false),
    ok = sys:suspend(kernel_refc),
    Paused = try
        Owner ! die,
        receive {'DOWN',Ref,process,Owner,normal} -> ok after 5000 -> error(owner_alive) end,
        timer:sleep(100),
        IsOn()
    after
        ok = sys:resume(kernel_refc)
    end,
    ok = wait_empty(500),
    {Paused,IsOn(),erlang:system_flag(Key,false)}.

wait_empty(0) -> error(server_did_not_drain);
wait_empty(N) ->
    case sys:get_state(kernel_refc) of
        #{scheduler_wall_time:=M} when map_size(M) =:= 0 -> ok;
        _ -> timer:sleep(10), wait_empty(N-1)
    end.
