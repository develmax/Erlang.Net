#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
-export([worker/0,init/0]).
main(_) ->
    register(observer2731,self()),
    {C0,W0,0}=erlang:statistics(garbage_collection),
    true=erlang:garbage_collect(),
    {C1,W1,0}=erlang:statistics(garbage_collection),
    true=C1>C0 andalso W1>=W0,
    Old=erlang:system_flag(min_heap_size,376),
    233=Old,
    try
        [run(M,F,A) || {M,F} <- [{erlang,spawn_opt},{erlang,spawn_request},{proc_lib,spawn_opt}], A <- [2,3,4,5]],
        [run(proc_lib,F,5) || F <- [start,start_link,start_monitor]]
    after 376=erlang:system_flag(min_heap_size,Old) end,
    {module,heap_need}=code:load_abs("artifacts/spawn-2731/heap_need"),
    [pressure(N,K) || K <- [65535,0], N <- [300,465,466,467,608,609,610,611,612,613,1000]],
    Logger=erlang:system_flag(system_logger,self()),
    try [warnings(K) || K <- [65535,0]]
    after erlang:system_flag(system_logger,Logger) end.

init() -> proc_lib:init_ack(self()), worker().
worker() ->
    proc_lib:set_label({worker,17}),
    observer2731 ! {ready,self()},
    receive stop -> ok end.

run(M,F,A) ->
    Opts=[{min_heap_size,512},{fullsweep_after,7},{max_heap_size,#{size=>50000,kill=>false}}],
    Fun=fun ?MODULE:worker/0,
    Args=case {F,A} of
        {_,2}->[Fun,Opts];
        {_,3}->[node(),Fun,Opts];
        {_,4}->[?MODULE,worker,[],Opts];
        {Spawn,5} when Spawn==spawn_opt; Spawn==spawn_request -> [node(),?MODULE,worker,[],Opts];
        _->[?MODULE,init,[],5000,Opts]
    end,
    R=apply(M,F,Args),
    P=case F of
        spawn_request -> receive {spawn_reply,R,ok,Pid}->Pid after 5000->error(reply) end;
        start_monitor -> element(1,R);
        _->R
    end,
    receive {ready,P}->ok after 5000->error(ready) end,
    [{parent,Self},{label,{worker,17}},{min_heap_size,610},{fullsweep_after,7},
      {max_heap_size,#{size:=50000,kill:=false}},{heap_size,H}]=process_info(P,[parent,label,min_heap_size,fullsweep_after,max_heap_size,heap_size]),
    Self=self(),
    Defaults=process_info(P),
    {heap_size,H}=lists:keyfind(heap_size,1,Defaults),
    {garbage_collection,GC}=lists:keyfind(garbage_collection,1,Defaults),
    {min_heap_size,610}=lists:keyfind(min_heap_size,1,GC),
    {fullsweep_after,7}=lists:keyfind(fullsweep_after,1,GC),
    io:format("~w ~w ~w ~w~n",[M,F,A,H]),
    P!stop.

pressure(N,K) ->
    {P,R}=spawn_opt(heap_need,build,[self()],
        [monitor,{fullsweep_after,K},{max_heap_size,#{size=>N,error_logger=>false}}]),
    receive {'DOWN',R,process,P,Why}->io:format("need ~w ~w ~w~n",[K,N,Why]) after 5000->error(pressure) end.

warnings(K) ->
    {P,R}=spawn_opt(heap_need,build,[self()],
        [monitor,{fullsweep_after,K},{max_heap_size,#{size=>300,kill=>false}}]),
    receive {'DOWN',R,process,P,normal}->ok after 5000->error(warning_exit) end,
    io:format("warnings ~w ~w~n",[K,read(P,[])]).

read(P,Acc) ->
    receive
        {log,error,_,[P,300,N,false,true,_,I,Stack],_} when is_list(Stack) ->
            {heap_block_size,B}=lists:keyfind(heap_block_size,1,I),
            {heap_size,H}=lists:keyfind(heap_size,1,I),
            read(P,[{N,B,H}|Acc])
    after 200 -> lists:reverse(Acc) end.
