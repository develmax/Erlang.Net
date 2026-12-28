#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Dir]) ->
    [{module, Mod} = code:load_abs(filename:join(Dir, atom_to_list(Mod))) ||
        Mod <- [reset_protocol, seq_trace_SUITE]],
    {Rows,Queues} = monitored(fun reset_protocol:run/0),
    11 = length(Rows),
    2 = length(Queues),
    ok = file:write_file(filename:join(Dir,"oracle.etf"),term_to_binary({Rows,Queues})),
    [ok,ok,ok,ok,ok,ok,ok,ok] = monitored(fun() -> seq_trace_SUITE:print([]) end),
    ok = monitored(fun() -> seq_trace_SUITE:send([]) end),
    ok = monitored(fun() -> seq_trace_SUITE:trace_exit([]) end),
    [ok = monitored(fun() -> reset_protocol:receive_barrier(Mode,Ts) end) ||
        Mode <- [consumed,pending,split],
        Ts <- [no_timestamp,timestamp,monotonic_timestamp,strict_monotonic_timestamp]],
    ok = monitored(fun() -> seq_trace_SUITE:recv([]) end),
    io:format("ok oracle reset=11 queues=2 barriers=12 seq_trace_SUITE=print,send,recv,trace_exit~n").

monitored(Fun) ->
    Parent = self(),
    {Pid,M} = spawn_monitor(fun() -> Parent ! {self(),Fun()} end),
    receive
        {Pid,Value} ->
            receive {'DOWN',M,process,Pid,Why} -> normal = Why, Value after 5000 -> error(termination) end;
        {'DOWN',M,process,Pid,Why} -> error({failed,Why})
    after 60000 -> error(timeout)
    end.
