-module(reset_protocol).
-export([run/0,receive_barrier/2]).

run() ->
    T = spawn(fun() -> receive stop -> ok end end),
    true = seq_trace:reset_trace(),
    false = seq_trace:set_system_tracer(T),
    try
        Inputs = [true,false,[],0,-1,1 bsl 128,0.0,<<>>,#{},[ok|false],{any,[value]}],
        Rows = [row(X, T) || X <- Inputs],
        Queues = [queue(Mode) || Mode <- [on_heap,off_heap]],
        {Rows,Queues}
    after
        true = seq_trace:reset_trace(),
        T = seq_trace:set_system_tracer(false),
        T ! stop
    end.

row(X, T) ->
    seq_trace:set_token(label,{before,X}),
    seq_trace:set_token(serial,{5,7}),
    seq_trace:set_token(print,true),
    Before = fields(),
    Reset = erlang:system_flag(reset_seq_trace,X),
    After = fields(),
    OldLabel = seq_trace:set_token(label,19),
    {Flags,Label,Serial,Self,Last} = seq_trace:set_token([]),
    true = Self =:= self(),
    {X,Before,Reset,After,OldLabel,{Flags,Label,Serial,Last},T =:= seq_trace:get_system_tracer()}.

fields() ->
    {seq_trace:get_token(label),seq_trace:get_token(serial),seq_trace:get_token(print)}.

queue(Mode) ->
    process_flag(message_queue_data, Mode),
    A = erlang:alias([priority]),
    seq_trace:set_token(label,{queued,Mode}),
    seq_trace:set_token(serial,{5,7}),
    self() ! {ordinary,Mode},
    ok = erlang:send(A,{priority,Mode},[priority]),
    true = seq_trace:reset_trace(),
    true = erlang:garbage_collect(),
    First = take(),
    Second = take(),
    true = erlang:unalias(A),
    seq_trace:set_token(label,{fresh,Mode}),
    self() ! {after_reset,Mode},
    Last = take(),
    true = seq_trace:reset_trace(),
    {Mode,First,Second,Last}.

take() ->
    receive Message -> {Message,fields()} after 5000 -> error(timeout) end.

%% Exercise both sides of the suite's one-millisecond scheduling window deterministically.
receive_barrier(Mode, TsType) ->
    true = seq_trace:reset_trace(),
    seq_trace_SUITE:start_tracer(),
    Parent = self(),
    Receiver = spawn(fun() ->
        A = alias([reply]),
        Parent ! {alias,A},
        case Mode of pending -> receive go -> ok end; _ -> ok end,
        receive alias_receive -> ok end,
        case Mode of
            split ->
                seq_trace:set_token([]),
                Parent ! first,
                receive go -> ok end;
            _ -> ok
        end,
        receive 'receive' -> ok end,
        seq_trace:set_token([]),
        Parent ! done
    end),
    Alias = receive {alias,A} -> A end,
    false = seq_trace:set_token('receive',true),
    case TsType of
        no_timestamp -> ok;
        _ -> false = seq_trace:set_token(TsType,true)
    end,
    Alias ! alias_receive,
    Alias ! alias_no_receive,
    Receiver ! 'receive',
    case Mode of
        pending -> true = seq_trace:reset_trace(), Receiver ! go;
        split -> receive first -> ok after 5000 -> error(first_timeout) end,
                 true = seq_trace:reset_trace(), Receiver ! go;
        consumed -> ok
    end,
    receive done -> ok after 5000 -> error(timeout) end,
    true = seq_trace:reset_trace(),
    case Mode of
        pending -> [] = seq_trace_SUITE:stop_tracer(0);
        split ->
            [{0,{'receive',_,Parent,Receiver,alias_receive},Ts}] = seq_trace_SUITE:stop_tracer(1),
            ok = timestamp(TsType, Ts);
        consumed ->
            [{0,{'receive',_,Parent,Receiver,alias_receive},Ts1},
             {0,{'receive',_,Parent,Receiver,'receive'},Ts2}] = seq_trace_SUITE:stop_tracer(2),
            ok = timestamp(TsType, Ts1),
            ok = timestamp(TsType, Ts2)
    end,
    ok.

timestamp(no_timestamp, no_timestamp) -> ok;
timestamp(timestamp, {M,S,U}) when is_integer(M), is_integer(S), is_integer(U) -> ok;
timestamp(monotonic_timestamp, T) when is_integer(T) -> ok;
timestamp(strict_monotonic_timestamp, {T,U}) when is_integer(T), is_integer(U) -> ok.
