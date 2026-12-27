#!/usr/bin/env escript
%%! -noshell -noinput
-mode(compile).

main([Output]) ->
    erlang:system_flag(system_logger,undefined),
    "29" = erlang:system_info(otp_release),
    4 = erlang:system_info(schedulers),
    Detected = erlang:system_info({internal_cpu_topology,detected}),
    Sparse = [{cpu,2,3,-1,2,1,7},{cpu,2,3,-1,2,9,6},
              {cpu,2,3,-1,4,1,5},{cpu,2,3,-1,4,9,4},
              {cpu,2,9,-1,5,1,3},{cpu,2,9,-1,5,9,2},
              {cpu,4,10,-1,2,1,1},{cpu,4,10,-1,2,9,0}],
    Subnodes = [{cpu,-1,3,2,2,0,5},{cpu,-1,3,2,2,1,7},
                {cpu,-1,3,3,4,0,0},{cpu,-1,3,3,4,1,2},
                {cpu,-1,8,6,4,0,1},{cpu,-1,8,6,4,1,3},
                {cpu,-1,8,9,5,0,6},{cpu,-1,8,9,5,1,4}],
    Single = [{cpu,0,0,-1,0,0,2}],
    Orders = [default_bind,spread,processor_spread,thread_spread,
              thread_no_node_processor_spread,no_node_processor_spread,
              no_node_thread_spread,no_spread,unbound],
    Flags = fun(Topology) ->
        [{internal_cpu_topology,Topology}] ++ [{scheduler_bind_type,O} || O <- Orders]
    end,
    Steps = Flags(undefined) ++ Flags(Sparse) ++ Flags(Subnodes) ++
            [{scheduler_bind_type,no_spread},
             {internal_cpu_topology,Single},{internal_cpu_topology,Sparse},
             {schedulers_online,2},{schedulers_online,4},
             {multi_scheduling,block_normal},{multi_scheduling,unblock_normal},
             {multi_scheduling,block},{multi_scheduling,unblock},
             {internal_cpu_topology,undefined},{scheduler_bind_type,unbound}],
    Results = [op(K,V) || {K,V} <- Steps],
    file:write_file(Output,term_to_binary({Detected,Results},[deterministic])).

op(K,V) ->
    Response = try erlang:system_flag(K,V) of
        Result -> {ok,Result}
    catch error:Reason -> {error,Reason}
    end,
    timer:sleep(50),
    Order = erlang:system_info(scheduler_bind_type),
    Bindings = erlang:system_info(scheduler_bindings),
    io:format("~w ~w ~w ~w ~w~n",[K,case is_list(V) of true -> length(V); false -> V end,element(1,Response),Order,Bindings]),
    {K,V,Response,Order,Bindings}.
