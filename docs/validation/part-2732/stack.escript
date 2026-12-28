#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
-compile(nowarn_deprecated_catch).
main(_) ->
    {module,heap_need}=code:load_abs("artifacts/stack-2732/heap_need"),
    [sample(F) || F <- [wait,nested,caught,guarded,both,recovered]],
    Parent=self(),
    {Worker,Mon}=spawn_monitor(fun() ->
    [io:format("source ~w~n",[L]) || {catchlevel,L} <- [
        inspect(Parent),
        (catch inspect(Parent)),
        (catch nested_source(Parent)),
        (try throw(a) catch throw:a -> inspect(Parent) end),
        (try inspect(Parent) after ok end)]] end),
    receive {'DOWN',Mon,process,Worker,normal}->ok after 5000->error(source) end,
    Old=erlang:system_flag(system_logger,self()),
    try [warnings(K,F,A) || K <- [65535,0], {F,A} <- [{build,1},{pair,2}]]
    after erlang:system_flag(system_logger,Old) end.

nested_source(P) -> try inspect(P) of V -> V catch _:_ -> failed end.
inspect(P) when is_pid(P) -> process_info(self(),catchlevel).

sample(F) ->
    {Pid,Ref}=spawn_monitor(heap_need,F,[self()]),
    wait(Pid,2000),
    [{stack_size,S},{garbage_collection_info,I},{catchlevel,L}]=process_info(Pid,[stack_size,garbage_collection_info,catchlevel]),
    {stack_size,S}=lists:keyfind(stack_size,1,I),
    io:format("~w ~w ~w~n",[F,S,L]),
    Pid!go,
    receive {'DOWN',Ref,process,Pid,normal}->ok after 5000->error(exit) end.

wait(_,0)->error(timeout);
wait(P,N)->case process_info(P,status) of
    {status,waiting}->ok;
    _->timer:sleep(1),wait(P,N-1)
end.

warnings(K,F,A) ->
    {P,R}=spawn_opt(heap_need,F,lists:duplicate(A,self()),
        [monitor,{fullsweep_after,K},{max_heap_size,#{size=>300,kill=>false}}]),
    receive {'DOWN',R,process,P,normal}->ok after 5000->error(warning_exit) end,
    io:format("~w ~w ~w~n",[F,K,read(P,[])]).

read(P,Acc) ->
    receive
        {log,error,_,[P,300,N,false,true,_,I,Stack],_} when is_list(Stack) ->
            {heap_block_size,B}=lists:keyfind(heap_block_size,1,I),
            {heap_size,H}=lists:keyfind(heap_size,1,I),
            {stack_size,S}=lists:keyfind(stack_size,1,I),
            read(P,[{N,B,H,S}|Acc])
    after 200 -> lists:reverse(Acc) end.
