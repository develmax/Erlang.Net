#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Dir]) ->
    [{module, Mod} = code:load_abs(filename:join(Dir, atom_to_list(Mod))) ||
        Mod <- [reset_protocol, seq_trace_SUITE]],
    {module,seq_trace} = code:ensure_loaded(seq_trace),
    {ok,{seq_trace,[{imports,Imports},{exports,Exports}]}} =
        beam_lib:chunks(code:which(seq_trace), [imports,exports]),
    [erlang] = lists:usort([M || {M,_,_} <- Imports]),
    15 = length(Imports),
    Public = Exports -- [{module_info,0},{module_info,1}],
    9 = length(Public),
    Calls = monitored(fun calls/0),
    Public = lists:usort([{F,length(Args)} || {F,Args,_,_,_} <- Calls]),
    ok = file:write_file(filename:join(Dir,"calls.etf"),term_to_binary({Public,Calls})),
    {Rows,Queues} = monitored(fun reset_protocol:run/0),
    11 = length(Rows),
    2 = length(Queues),
    ok = file:write_file(filename:join(Dir,"oracle.etf"),term_to_binary({Rows,Queues})),
    ok = monitored(fun() -> seq_trace_SUITE:token_set_get([]) end),
    [ok,ok,ok,ok,ok,ok,ok,ok] = monitored(fun() -> seq_trace_SUITE:print([]) end),
    ok = monitored(fun() -> seq_trace_SUITE:send([]) end),
    ok = monitored(fun() -> seq_trace_SUITE:trace_exit([]) end),
    ok = monitored(fun() -> seq_trace_SUITE:old_heap_token([]) end),
    ok = monitored(fun() -> seq_trace_SUITE:mature_heap_token([]) end),
    [ok = monitored(fun() -> reset_protocol:receive_barrier(Mode,Ts) end) ||
        Mode <- [consumed,pending,split],
        Ts <- [no_timestamp,timestamp,monotonic_timestamp,strict_monotonic_timestamp]],
    ok = monitored(fun() -> seq_trace_SUITE:recv([]) end),
    io:format("ok oracle calls=~p reset=11 queues=2 barriers=12 seq_trace_SUITE=token_set_get,print,send,recv,trace_exit,old_heap_token,mature_heap_token~n",
              [length(Calls)]).

calls() ->
    Keys = [label, serial, print, send, 'receive', timestamp, strict_monotonic_timestamp,
            monotonic_timestamp, spawn, sequential_trace_token, invalid, 1],
    Read = [{get_token,[Key]} || Key <- Keys],
    Write = [{set_token,[Key,V]} || Key <- Keys, V <- [true,false,bad]],
    Limit = 1 bsl 59,
    Serials = [{set_token,[serial,{Left,Right}]} ||
        Left <- [-Limit-1,-Limit,-1,0,3,Limit-1,Limit],
        Right <- [-Limit-1,-Limit,-1,0,7,Limit-1,Limit]],
    Masks = [{set_token,[{Flags,{label,Flags},7,ignored,5}]} ||
        Flags <- lists:seq(0,63) ++ [-1,-17,128,1 bsl 120 + 42]],
    Steps = [{reset_trace,[]}, {get_token,[]}, {set_token,[[]]}, {get_system_tracer,[]}] ++ Read ++
        [{set_system_tracer,[bad]}, {set_system_tracer,[{1,value}]},
         {set_system_tracer,[{erlang,value}]}, {set_system_tracer,[{missing_seq_module,value}]},
         {set_system_tracer,[self()]}, {get_system_tracer,[]}, {set_system_tracer,[false]},
         {reset_trace,[]}, {print,[empty]}, {print,[0,empty]},
         {set_token,[{63,"label",7,self(),5}]}, {get_token,[]}, {set_token,[[]]},
         {set_token,[label,17]}, {get_token,[]}, {reset_trace,[]},
         {set_token,[label,19]}, {get_token,[]}] ++ Read ++ Write ++ Serials ++ Masks ++
        [{set_token,[bad]}, {set_token,[[bad]]}, {set_token,[{1,2,3,4}]},
         {set_token,[{bad,mutated,2,self(),0}]}, {set_token,[{1.5,mutated,2,self(),0}]},
         {set_token,[{4,new_label,bad,self(),6}]}, {set_token,[{4,new_label2,4,self(),bad}]},
         {set_token,[{4,3,5,any,7}]}, {print,[2,bad]}, {print,[3,good]},
         {print,[atom,bad]}, {print,[false,bad]}, {print,[{a,b},other]}, {print,[any]},
         {set_token,[label,{a,b}]}, {print,[{a,b},tuple]},
         {set_token,[sequential_trace_token,[]]}, {get_token,[]}, {reset_trace,[]}],
    [call(F,Args) || {F,Args} <- Steps].

call(F,Args) ->
    Value = try apply(seq_trace, F, Args) of
        X -> {return,X}
    catch
        Class:Reason:Stack ->
            {Class,Reason,[Frame || {M,_,_,_}=Frame <- Stack,
                                   M =:= erlang orelse M =:= seq_trace orelse M =:= missing_seq_module]}
    end,
    portable({F,Args,Value,seq_trace:get_token(),seq_trace:get_system_tracer()}).

portable(Pid) when is_pid(Pid) ->
    true = Pid =:= self(),
    seq_probe_self;
portable(Tuple) when is_tuple(Tuple) ->
    list_to_tuple([portable(Item) || Item <- tuple_to_list(Tuple)]);
portable([H|T]) -> [portable(H)|portable(T)];
portable(Other) -> Other.

monitored(Fun) ->
    Parent = self(),
    {Pid,M} = spawn_monitor(fun() -> Parent ! {self(),Fun()} end),
    receive
        {Pid,Value} ->
            receive {'DOWN',M,process,Pid,Why} -> normal = Why, Value after 5000 -> error(termination) end;
        {'DOWN',M,process,Pid,Why} -> error({failed,Why})
    after 60000 -> error(timeout)
    end.
