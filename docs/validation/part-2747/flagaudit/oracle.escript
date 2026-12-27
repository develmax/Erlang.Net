#!/usr/bin/env escript
-mode(compile).

main([Dir,Output|Options]) ->
    {module,flag_protocol}=code:load_abs(filename:join(Dir,"flag_protocol")),
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->Parent!{self(),run(Options)} end),
    Result=receive
        {Pid,X} ->
            receive {'DOWN',Ref,process,Pid,Why} -> normal=Why,X after 5000 -> error(termination) end;
        {'DOWN',Ref,process,Pid,E} -> error({failed,E})
    after 60000 -> error(timeout)
    end,
    {_,Rows}=Result,
    ok=file:write_file(Output,term_to_binary(Result)),
    io:format("ok oracle rows=~p errors=~p~n",[length(Rows),length([C || {_,_,{C,_,_},_} <- Rows])]).

run(Options) ->
    N=flag_protocol:system_info(schedulers_online),
    1=flag_protocol:system_info(dirty_cpu_schedulers_online),
    {Dead,Ref}=spawn_monitor(fun()->ok end),
    receive {'DOWN',Ref,process,Dead,normal} -> ok end,
    Self=self(),
    ok=tracer_lifetime(),
    Logger=flag_protocol:system_info(system_logger),
    Target=case Options of ["unbound"] -> Self; _ -> undefined end,
    Logger=flag_protocol:system_flag(system_logger,Target),
    Topology=flag_protocol:system_info({internal_cpu_topology,used}),
    Topology=flag_protocol:system_flag(internal_cpu_topology,[{cpu,-1,0,-1,0,0,0}]),
    try
        Cases=case Options of
            [] -> cases(N,Self,Dead);
            ["open"] -> open_cases();
            ["allocators"] -> allocator_cases();
            ["threshold"] -> threshold_cases();
            ["owners"] -> owner_cases();
            ["unbound"] -> unbound_cases(N)
        end,
        Rows=[encode(row(K,V,Options),Self,Dead) || {K,Values} <- Cases, V <- Values],
        case Options of
            ["unbound"] -> {message_queue_len,0}=process_info(Self,message_queue_len);
            _ -> ok
        end,
        {N,Rows}
    after
        flag_protocol:system_flag(internal_cpu_topology,undefined),
        flag_protocol:system_flag(system_logger,Logger)
    end.

tracer_lifetime() ->
    lists:foreach(fun(Read) ->
        {P,R}=spawn_monitor(fun()-> receive stop->ok end end),
        false=flag_protocol:system_flag(sequential_tracer,{erl_tracer,P}),
        {sequential_tracer,P}=flag_protocol:system_info(sequential_tracer),
        P!stop,
        receive {'DOWN',R,process,P,normal}->ok after 5000->error(tracer_retirement) end,
        Before=case Read of
            true -> {sequential_tracer,false}=flag_protocol:system_info(sequential_tracer), false;
            false -> P
        end,
        Before=flag_protocol:system_flag(sequential_tracer,false)
    end,[false,true]),
    ok.

cases(N,Self,Dead) ->
    Bad=[bad_atom,1.0,1 bsl 80,-1,[x|tail],{},#{},<<"x">>,[],{wrong,wrong}],
    Max=(1 bsl 59)-1,
    Restored=#{size=>0,kill=>true,error_logger=>true,include_shared_binaries=>false},
    [{multi_scheduling,Bad++[true,false,unblock,unblock_normal,block_normal,block_normal,block,
                              block,unblock,unblock_normal,unblock,unblock_normal,unblock]},
     {schedulers_online,Bad++[false,0,N+1,1,N,N]},
     {dirty_cpu_schedulers_online,Bad++[true,0,2,1]},
     {fullsweep_after,Bad++[true,0,1,65534,65535,65536,65537,Max,Max+1,0,65535]},
     {min_heap_size,Bad++[true,Max+1,0,1,11,12,13,37,38,39,232,233,234,375,376,377,750,233]},
     {min_bin_vheap_size,Bad++[true,Max+1,0,1,12,13,232,233,234,46421,46422,46423,46422]},
     {max_heap_size,Bad++[true,0,1,232,233,234,Max,Max+1,0,
                           #{size=>0,kill=>false},#{size=>233,error_logger=>false},
                           #{size=>233,include_shared_binaries=>true},233,0,
                           #{size=>234,ignored_key=>true},#{kill=>true},#{size=>-1},
                           #{size=>Max+1},#{size=>true},#{size=>12},#{size=>0,kill=>1},
                           #{size=>0,error_logger=>undefined},#{size=>0,include_shared_binaries=>no},
                           Restored,Restored]},
     {debug_flags,Bad++[true,false,0,Self,Dead]},
     {backtrace_depth,Bad++[true,0,bad_atom,1,bad_atom,63,64,65,Max,Max+1,8,8]},
     {trace_control_word,Bad++[true,false,0,1,16#7fffffff,16#80000000,16#ffffffff,16#100000000,0]},
     {sequential_tracer,Bad++[true,undefined,false,Self,Self,Dead,{erl_tracer,Self},
                               {erl_tracer,Dead},{erl_tracer,false},false,false]},
     {reset_seq_trace,Bad++[true,false,0,Self,Dead]},
     {scheduler_wall_time,Bad++[0,reset,false,true,true,false,false,false]},
     {time_offset,Bad++[true,false,0,finalize,finalize]},
     {microstate_accounting,Bad++[0,reset,true,true,reset,false,false,reset]},
     {outstanding_system_requests_limit,Bad++[true,0,1,134217726,134217727,134217728,Max,Max+1,N*2]},
     {scheduling_statistics,Bad++[true,false,0,enable,clear,disable,clear]},
     {internal_cpu_topology,Bad++[[{cpu,-1,0,-1,0,0,4}]]},
     {cpu_topology,Bad++[{logical,1},[{processor,{logical,3}}],undefined]},
     {scheduler_bind_type,Bad++[true,false,0,bound]},
     {erts_alloc,Bad++[true,false,0,{unknown,sbct,123},{mseg_alloc,sbct,123},
                       {ets_alloc,sbct,wrong},{ets_alloc,0,123},{ets_alloc,sbct,-1},
                       {ets_alloc,sbct,1 bsl 64}]},
     {system_logger,Bad++[true,false,Self,Dead,logger,undefined,Self,undefined]},
     {unsupported_flag,[self,[],0]},{message_queue_data,[on_heap,off_heap]},
     {1,[true]},{[],[false]},{{unknown,flag},[true]},{#{},[false]}].

unbound_cases(N) ->
    [{scheduler_bind_type,[unbound,bad_atom,0,#{},[]]},
     {schedulers_online,[1]},
     {scheduler_bind_type,[unbound,bound,unbound]},
     {schedulers_online,[N]},
     {scheduler_bind_type,[unbound]}].

allocator_names() ->
    [sys_alloc,temp_alloc,sl_alloc,std_alloc,ll_alloc,eheap_alloc,ets_alloc,fix_alloc,
           literal_alloc,binary_alloc,driver_alloc,test_alloc,sys_aligned_alloc,mseg_alloc,
           alloc_util,erts_mmap].

threshold_cases() ->
    Values=[-1,0,3998,3999,4000,4001,4096,256000,524288,
            (1 bsl 32)-1,1 bsl 32,1 bsl 59,(1 bsl 63)-1,1 bsl 63,
            (1 bsl 64)-1,1 bsl 64,1 bsl 65,0.5,invalid,524288],
    [{erts_alloc,[{ets_alloc,sbct,V} || V <- Values]}].

owner_cases() ->
    [{erts_alloc,[{Name,sbct,V} || Name <- allocator_names(), V <- [4000,256000,524288]]}].

allocator_cases() ->
    Names=allocator_names(),
    Inputs=[{other,-1},{other,1 bsl 65},{sbct,-1},{sbct,0},{sbct,3999},{sbct,1 bsl 64}],
    [{erts_alloc,[{Name,Key,Value} || Name <- Names, {Key,Value} <- Inputs]}].

open_cases() ->
    [{scheduler_bind_type,[unbound,default_bind,spread,processor_spread,thread_spread,
                            thread_no_node_processor_spread,no_node_processor_spread,
                            no_node_thread_spread,no_spread,unbound]},
     {erts_alloc,[{Name,other,0} || Name <- [sys_alloc,temp_alloc,sl_alloc,std_alloc,ll_alloc,
                                             eheap_alloc,ets_alloc,fix_alloc,literal_alloc,
                                             binary_alloc,driver_alloc,sys_aligned_alloc]]
                  ++ [{sys_alloc,sbct,256000},{ets_alloc,sbct,256000},{binary_alloc,other,-1}]}].

row(K,V,Options) ->
    R=try flag_protocol:system_flag(K,V) of
        Value -> {ok,Value}
    catch C:E:S -> {C,E,[F || {erlang,_,_,_}=F <- S]} end,
    ObservedState=case Options of
        ["unbound"] ->
            Notice=case K of
                scheduler_bind_type ->
                    Me=self(), Leader=group_leader(),
                    receive
                        {log,Level,Fmt,[Text],#{pid:=Me,gl:=Leader,time:=T,error_logger:=Origin}=M}
                            when is_integer(T), T>0, map_size(M)=:=4 -> {Level,Fmt,Text,Origin}
                    after 5000 -> error({missing_warning,V}) end;
                _ -> none
            end,
            {flag_protocol:system_info(schedulers_online),
             flag_protocol:system_info(scheduler_bind_type),
             flag_protocol:system_info(scheduler_bindings), Notice};
        _ -> state(K)
    end,
    {K,V,R,ObservedState}.

state(multi_scheduling=K) ->
    {flag_protocol:system_info(K),flag_protocol:system_info(multi_scheduling_blockers),
     flag_protocol:system_info(normal_multi_scheduling_blockers)};
state(K) when K=:=fullsweep_after; K=:=min_heap_size; K=:=min_bin_vheap_size;
              K=:=max_heap_size; K=:=sequential_tracer; K=:=system_logger;
              K=:=outstanding_system_requests_limit; K=:=trace_control_word; K=:=time_offset;
              K=:=schedulers_online; K=:=dirty_cpu_schedulers_online -> flag_protocol:system_info(K);
state(scheduler_wall_time) ->
    case flag_protocol:statistics(scheduler_wall_time) of
        undefined -> disabled;
        [_|_] -> enabled
    end;
state(K) when K=:=internal_cpu_topology; K=:=cpu_topology ->
    {flag_protocol:system_info({internal_cpu_topology,defined}),flag_protocol:system_info({cpu_topology,defined})};
state(_) -> no_query.

encode(P,P,_) -> '$actor';
encode(P,_,P) -> '$dead';
encode(T,S,D) when is_tuple(T) -> list_to_tuple([encode(V,S,D)||V<-tuple_to_list(T)]);
encode([H|T],S,D) -> [encode(H,S,D)|encode(T,S,D)];
encode(T,_,_) -> T.
