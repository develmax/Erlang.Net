#!/usr/bin/env escript
-mode(compile).

main([Dir,Output]) ->
    {module,statistics_protocol}=code:load_abs(filename:join(Dir,"statistics_protocol")),
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->Parent!{self(),run()} end),
    Result=receive
        {Pid,X} -> receive {'DOWN',Ref,process,Pid,Why} -> normal=Why,X after 5000 -> error(termination) end;
        {'DOWN',Ref,process,Pid,E} -> error({failed,E})
    after 90000 -> error(timeout)
    end,
    {_,Samples,Invalid,Actions}=Result,
    ok=file:write_file(Output,term_to_binary(Result)),
    %% Spawn each MFA as a root process. An uncaught exception in that
    %% process has no escript, list-comprehension or assertion frames.
    ok=logger:set_primary_config(level,none),
    Roots=[{Phase,Key,root(erlang,statistics,Key),root(statistics_protocol,sample,Key)}
           || {Phase,Key,_}<-Invalid],
    ok=file:write_file(Output++".roots",term_to_binary(Roots)),
    io:format("ok oracle samples=~p invalid=~p actions=~p~n",
        [length(Samples)*length(keys()),length(Invalid),length(Actions)]).

root(Module,Function,Key) ->
    {Pid,Ref}=spawn_monitor(Module,Function,[Key]),
    receive
        {'DOWN',Ref,process,Pid,{badarg,Stack}} -> {error,badarg,Stack};
        {'DOWN',Ref,process,Pid,Why} -> error({unexpected_exit,Module,Key,Why})
    after 5000 -> error({timeout,Module,Key})
    end.

keys() ->
    [active_tasks,active_tasks_all,context_switches,exact_reductions,garbage_collection,io,
     microstate_accounting,reductions,run_queue,run_queue_lengths,run_queue_lengths_all,
     run_queues,runtime,scheduler_wall_time,scheduler_wall_time_all,total_active_tasks,
     total_active_tasks_all,total_run_queue_lengths,total_run_queue_lengths_all,wall_clock].

bad() ->
    [unknown,garbage_collect,scheduled_wall_time,cpu_time,run_queue_length,run_queues_all,
     scheduler_id,schedulers,scheduling_statistics,total_reductions,statistics,true,false,
     undefined,0,-1,1 bsl 75,1.0,[],[wall_clock],[runtime|improper],#{},<<1>>,<<3:3>>,
     {runtime},{garbage_collection,self_pid}].

invalid(Phase) ->
    [{Phase,Key,try statistics_protocol:sample(Key) of
        V->error({accepted,Key,V})
    catch error:badarg:S ->
        [{erlang,statistics,[Key],_},{statistics_protocol,sample,1,_}|_]=S,
        {error,badarg,S}
    end} || Key<-bad()].

sample(Phase) ->
    {Phase,[begin {ok,Value}=statistics_protocol:sample(K), {K,Value} end || K<-keys()]}.

flag(K,V) -> {flag,K,V,statistics_protocol:flag(K,V)}.

marker(Action) ->
    self()!unrelated,
    Result=flag(microstate_accounting,Action),
    Query=statistics_protocol:query(),
    receive unrelated->ok after 3000->error(lost_marker) end,
    {marker,Result,Query,statistics_protocol:query()}.

io_work() ->
    {ok,Installed}=erl_ddll:loaded_drivers(),
    true=lists:member("ram_file_drv",Installed),
    Port=open_port({spawn,ram_file_drv},[binary]),
    {ok,Before}=statistics_protocol:sample(io),
    Rows=[begin
        true=erlang:port_command(Port,Command),
        Response=receive {Port,{data,Data}}->Data after 5000->error(port_timeout) end,
        {ok,Io}=statistics_protocol:sample(io),
        {Command,Response,erlang:port_info(Port,input),erlang:port_info(Port,output),Io}
    end || Command<-[<<1,3:32,42,36,98>>,<<2,3:32>>]],
    true=port_close(Port),
    {ok,After}=statistics_protocol:sample(io),
    {io,Before,Rows,After}.

run() ->
    Normal=erlang:system_info(schedulers),
    Dirty=erlang:system_info(dirty_cpu_schedulers),
    Io=erlang:system_info(dirty_io_schedulers),
    Initial=sample(initial),
    Before=invalid(initial),
    Marker=marker(reset),
    Idle=sample(idle_reset),
    W1=flag(scheduler_wall_time,true),
    W2=flag(scheduler_wall_time,true),
    M1=flag(microstate_accounting,true),
    M2=flag(microstate_accounting,true),
    Active=sample(enabled),
    %% Cross a millisecond boundary even when all samples would otherwise
    %% finish in one wall_clock tick on a single scheduler.
    receive after 20->ok end,
    Work=io_work(),
    Bump={bump,statistics_protocol:bump(4000)},
    Collect={collect,statistics_protocol:collect()},
    AfterWork=sample(work),
    M3=marker(reset),
    Reset=sample(enabled_reset),
    S1=flag(schedulers_online,1),
    Offline=sample(offline),
    S2=flag(schedulers_online,Normal),
    Restored=sample(restored),
    M4=flag(microstate_accounting,false),
    M5=flag(microstate_accounting,false),
    W3=flag(scheduler_wall_time,false),
    W4=flag(scheduler_wall_time,false),
    Disabled=sample(disabled),
    M6=marker(reset),
    Final=sample(final_reset),
    After=invalid(final_reset),
    {{Normal,Dirty,Io},
     [Initial,Idle,Active,AfterWork,Reset,Offline,Restored,Disabled,Final],
     Before++After,[Marker,W1,W2,M1,M2,Work,Bump,Collect,M3,S1,S2,M4,M5,W3,W4,M6]}.
