#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Dir]) ->
    {module, memory_case} = code:load_abs(filename:join(Dir,"memory_case")),
    run(on_heap),
    run(off_heap).

run(Mode) ->
    seq_trace:set_token([]),
    Parent = self(),
    P = spawn(fun() -> memory_case:target(Parent, Mode) end),
    receive ready -> ok after 5000 -> exit(start) end,
    Report = fun(Key) -> report(P, Mode, Key) end,
    Report(initial),
    link(P), Report(link),
    unlink(P), Report(unlink),
    Ref = monitor(process, P), Report(monitor),
    Other = monitor(process, P, [{alias,demonitor}]), Report(monitor2),
    demonitor(Ref), demonitor(Other), Report(demonitor),
    send(P, register),
    Named = monitor(process, memory_probe), Report(named),
    demonitor(Named),
    send(P, unregister), Report(release),
    [begin
        send(P, -1000 - N),
        Report("saved" ++ integer_to_list(N))
    end || N <- [8,17,0]],
    send(P, collect), Report(collect),
    P ! 42, Report(small),
    P ! {a, Parent, b, 1}, Report(tuple),
    P ! binary:copy(<<0>>,120), Report(large_binary),
    P ! binary:copy(<<0>>,23), Report(small_binary),
    P ! lists:seq(1,40), Report(list),
    send(P, collect), Report(collect_queued),
    send(P, drain), Report(empty),
    lists:foreach(fun(N) ->
        send(P, -N),
        Report("put" ++ integer_to_list(N))
    end, [1,7,8,9,10,12,18,33,64,80,128,256]),
    send(P, replace), Report(replaced),
    send(P, clear), Report(erase_one),
    send(P, erase), Report(erase_all),
    send(P, collect), Report(cleared),
    [begin
        erlang:trace(P, true, [F]),
        Report(F),
        erlang:trace(P, false, [F])
    end || F <- [send,'receive',call,arity,timestamp,monotonic_timestamp,strict_monotonic_timestamp]],
    Report(tracing_off),
    {sequential_trace_token,[]} = process_info(P, sequential_trace_token),
    exit(P, kill).

send(P,Command) ->
    P ! Command,
    receive done -> ok after 3000 -> exit(stuck) end.

report(P,Mode,Key) ->
    [{memory,M},{total_heap_size,Total},{heap_size,Heap},
     {message_queue_len,L},{trace,T},{memory,M}] =
        process_info(P,[memory,total_heap_size,heap_size,message_queue_len,trace,memory]),
    io:format("~s ~s ~B ~B ~B ~B ~B ~B~n",[Mode,Key,M,Total,Heap,L,T,M-8*Total]).
