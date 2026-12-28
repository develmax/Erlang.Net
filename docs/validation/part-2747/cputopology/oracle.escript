#!/usr/bin/env escript
-mode(compile).
-define(E,cpu_topology).
-define(I,internal_cpu_topology).
-define(D,set_cpu_topology).

main([Dir,Output]) ->
    {module,topology_protocol} = code:load_abs(filename:join(Dir,"topology_protocol")),
    Parent = self(),
    {Pid,Ref} = spawn_monitor(fun() -> Parent ! {self(),run()} end),
    Result = receive
        {Pid,X} ->
            receive {'DOWN',Ref,process,Pid,Reason} -> normal = Reason, X after 5000 -> error(termination) end;
        {'DOWN',Ref,process,Pid,Why} -> error({failed,Why})
    after 45000 -> error(timeout)
    end,
    {_,Rows} = Result,
    ok = file:write_file(Output,term_to_binary(Result)),
    io:format("ok oracle rows=~p warnings=~p errors=~p~n",
        [length(Rows),length([X1 || {_,_,_,_,X1} <- Rows,X1=/=none]),
         length([X2 || {_,_,{error,_,_}=X2,_,_} <- Rows])]).

run() ->
    Me = self(),
    Logger = erlang:system_flag(system_logger,Me),
    try
        Initial = topology_protocol:system_info({?I,used}),
        Initial = topology_protocol:system_info({?I,detected}),
        Seed = [{cpu,-1,0,-1,0,0,0}],
        Initial = topology_protocol:system_flag(?I,Seed),
        Seed = topology_protocol:system_info({?I,defined}),
        Simple = [{processor,{logical,42}}],
        Threads = [{processor,[{core,[{thread,{logical,0}},{thread,{logical,1}}]},
                               {core,{logical,2}}]}],
        External = [wrong,true,[],0,-1,1.0,1 bsl 100,<<"cpu">>,#{}, {logical,0},
                    {logical,-1},{logical,65535},{logical,65536},{logical,1 bsl 100},{logical,1.0},
                    {logical,0,1},[{logical,4}],{},[{}],[{processor,[]}],
                    Simple,Threads,[{processor,[],{logical,2}}],
                    [{processor,[bogus],{logical,9}}],[{core,{logical,6}},{core,{logical,7}}],
                    [{thread,{logical,8}},{thread,{logical,9}}],
                    [{processor,{logical,4}},{processor,{logical,4}}],
                    [{node,[{processor,{logical,3}}]},{node,[{processor,{logical,2}}]}],
                    [{processor,[{node,{logical,6}},{node,{logical,7}}]}],
                    [{processor,{logical,1}}|bad_tail],[{cpu,0,0,0,0,0,0}],Simple],
        Internal = [wrong,[],false,0,#{},[{cpu,0}],[{bogus,-1,0,-1,0,0,0}],
                    [{cpu,-1,0,-1,0,0,0}|wrong],Seed,
                    [{cpu,-1,0,-1,0,0,0},{cpu,-1,0,-1,0,0,0}],
                    [{cpu,-1,0,-1,0,0,0},{cpu,-1,0,-1,0,0,1}],
                    [{cpu,-1,0,-1,0,0,0},{cpu,-1,0,-1,1,0,0}],
                    [{cpu,-1,3,-1,0,0,4},{cpu,-1,1,-1,0,0,2}],
                    [{cpu,-1,0,-1,0,0,0},{cpu,1,1,-1,0,0,1}],
                    [{cpu,0,0,-1,0,0,0},{cpu,1,0,-1,0,0,1}]] ++
                   [[setelement(I,{cpu,-1,0,-1,0,0,42},V)] || I <- lists:seq(2,7), V <- [-2,-1,0,65535,65536]],
        Direct = [wrong,[],{logical,65536},{logical,53},Simple,Threads],
        Rows = [row(K,V) || {K,Vs} <- [{?E,External},{?I,Internal},{?D,Direct},{?E,[undefined]}], V <- Vs],
        {message_queue_len,0} = process_info(Me,message_queue_len),
        Initial = topology_protocol:system_info({?I,used}),
        {Seed,Rows}
    after Me = erlang:system_flag(system_logger,Logger) end.

row(Key,Value) ->
    R = try case Key of
            ?D -> topology_protocol:set_cpu_topology(Value);
            _ -> topology_protocol:system_flag(Key,Value)
        end of
        Previous -> {ok,Previous}
    catch C:E:S -> {C,E,[Frame || {erlang,_,_,_}=Frame <- S]} end,
    Internal = topology_protocol:system_info({?I,defined}),
    External = topology_protocol:system_info({?E,defined}),
    case Internal of
        undefined -> undefined = External;
        _ -> Internal = topology_protocol:system_info({?I,used}),
             External = topology_protocol:system_info(?E)
    end,
    Warning = case Key of
        ?E ->
            Me=self(), Leader=group_leader(),
            receive
                {log,Level,Fmt,[Text],#{pid:=Me,gl:=Leader,time:=When,error_logger:=Origin}=M}
                    when is_integer(When), When>0, map_size(M)=:=4 -> {Level,Fmt,Text,Origin}
            after 5000 -> error({missing_warning,Value}) end;
        _ -> none
    end,
    {Key,Value,R,{Internal,External},Warning}.
