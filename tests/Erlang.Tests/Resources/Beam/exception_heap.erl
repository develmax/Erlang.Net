-module(exception_heap).
-export([run/1, worker/5]).

run({Mode,N,Depth}) ->
    Old = erlang:system_flag(backtrace_depth, Depth),
    try
        {P,M} = spawn_monitor(?MODULE,worker,[self(),Mode,N,bad,Depth]),
        try
            Reply = receive {P,Payload} -> Payload; {'DOWN',M,process,P,R} -> error({failed,R})
                    after 5000 -> error(no_answer) end,
            wait(P,10000),
            {garbage_collection_info,G} = process_info(P,garbage_collection_info),
            {Reply,{get(heap_size,G),get(stack_size,G),get(recent_size,G),
                    get(old_heap_size,G),get(heap_block_size,G),get(mbuf_size,G)}}
        after
            P ! finish,
            receive {'DOWN',M,process,P,normal} -> ok after 5000 -> error(no_down) end
        end
    after erlang:system_flag(backtrace_depth,Old) end.

get(K,[{K,V}|_]) -> V;
get(K,[_|T]) -> get(K,T).

wait(_,0) -> error(not_waiting);
wait(P,N) ->
    case process_info(P,status) of
        {status,waiting} -> ok;
        _ -> erlang:yield(), wait(P,N-1)
    end.

worker(Parent,Mode,N,Value,_) ->
    true=erlang:garbage_collect(),
    Reply = case Mode of
        build -> cooked(Value);
        rethrow -> retry(Value);
        _ -> repeat(Mode,N,Value)
    end,
    Parent ! {self(),Reply},
    receive finish -> ok end.

repeat(_,0,_) -> ok;
repeat(Mode,N,Value) ->
    try
        case Mode of
            flag -> erlang:process_flag(min_heap_size,Value);
            abs_call -> erlang:abs(Value);
            error_call -> erlang:error(Value);
            throw_call -> erlang:throw(Value);
            exit_call -> erlang:exit(Value);
            element_call -> erlang:element(1,Value);
            ref_call -> erlang:demonitor(Value,[flush]);
            triple -> erlang:setelement(1,Value,Value);
            eq -> ok
        end
    of _ -> ok
    catch _:Reason when Reason =:= Value; Reason =:= badarg -> ok end,
    repeat(Mode,N-1,Value).

cooked(V) ->
    try erlang:process_flag(min_heap_size,V)
    catch Class:Reason:Stack ->
        true=erlang:garbage_collect(),
        {Class,Reason,Stack}
    end.

retry(V) ->
    try nested(V)
    catch Class:Reason:Stack ->
        true=erlang:garbage_collect(),
        {Class,Reason,Stack}
    end.

nested(V) ->
    try erlang:process_flag(min_heap_size,V)
    catch error:badarg:Stack ->
        true=erlang:garbage_collect(),
        erlang:raise(error,badarg,Stack)
    end.
