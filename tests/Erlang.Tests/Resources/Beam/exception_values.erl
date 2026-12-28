-module(exception_values).
-export([run/1, worker/5]).

run({Mode,N,Depth}) ->
    Old = erlang:system_flag(backtrace_depth, Depth),
    try
        {P,M} = spawn_monitor(?MODULE,worker,[self(),Mode,N,{bad,[N,Depth]},Depth]),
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
    Reply = cascade(N,Mode,Value),
    Parent ! {self(),Reply},
    receive finish -> ok end.

cascade(0,Mode,V) ->
    try risky(Mode,V) of
        _ -> unexpected
    catch Class:Reason:Stack ->
        true=erlang:garbage_collect(),
        {Class,Reason,Stack}
    end;
cascade(N,Mode,V) ->
    Reply = cascade(N-1,Mode,V),
    {N,Reply}.

risky(flag,V) -> erlang:process_flag(min_heap_size,V);
risky(abs_call,V) -> erlang:abs(V);
risky(triple,V) -> erlang:setelement(0,V,V);
risky(ref_call,V) -> erlang:demonitor(V,[flush]);
risky(error_call,V) -> erlang:error(V);
risky(error_args,V) -> erlang:error(V,[V,V]);
risky(error_nonlist,V) -> erlang:error(V,undefined);
risky(error_three,V) -> erlang:error(V,[V,V],[{error_info,#{module=>my_failure}}]);
risky(error_info,V) -> erlang:error(V,[V,V],[{error_info,#{module=>my_failure,cause=>V}}]);
risky(error_badopt,V) -> erlang:error(V,[V,V],[{error_info,ignored}]);
risky(error_improper,V) -> erlang:error(V,[V|invalid]);
risky(throw_call,V) -> erlang:throw(V);
risky(exit_call,V) -> erlang:exit(V);
risky(match,V) -> {a,b}=V;
risky(map,V) -> maps:get(missing,V);
risky(head,V) -> hd(V);
risky(rethrow,V) ->
    try erlang:process_flag(min_heap_size,V)
    catch error:badarg:S ->
        true=erlang:garbage_collect(),
        erlang:raise(error,V,S)
    end.
