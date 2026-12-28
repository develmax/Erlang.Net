#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1 +A 1
-mode(compile).

main([]) ->
    Root = code:root_dir(),
    {ok,V} = file:read_file(filename:join([Root,"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(V),
    process_flag(trap_exit, true),
    Rows = [{Kind, Inspect, probe(Kind, Inspect)} ||
        Kind <- [untagged,label,send], Inspect <- [exchange,read_before_exchange]],
    io:format("~p~n", [Rows]).

probe(Kind, Inspect) ->
    erlang:seq_trace(sequential_trace_token, []),
    P = spawn_link(fun() ->
        false = erlang:system_flag(sequential_tracer, self()),
        case Kind of
            untagged -> ok;
            label -> erlang:seq_trace(label, child);
            send ->
                erlang:seq_trace(label, child),
                erlang:seq_trace(send, true)
        end
    end),
    receive {'EXIT',P,normal} -> ok after 5000 -> error(no_exit) end,
    case Inspect of
        exchange -> ok;
        read_before_exchange ->
            {sequential_tracer,false} = erlang:system_info(sequential_tracer)
    end,
    case erlang:system_flag(sequential_tracer, false) of
        P -> dead_pid;
        false -> false
    end.
