#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Dir]) ->
    {module, kernel_SUITE} = code:load_abs(filename:join(Dir, "kernel_SUITE")),
    ok = kernel_SUITE:refc([]),
    {ok, {kernel_refc, [{exports, Exports}, {imports, Imports}]}} =
        beam_lib:chunks(code:which(kernel_refc), [exports, imports]),
    [erlang, erts_internal, gen_server, maps] = lists:usort([M || {M, _, _} <- Imports]),
    R = [{M,F,A} || {M,F,A} <- Imports, M =/= erlang],
    R = [{erts_internal,scheduler_wall_time,1},{gen_server,call,3},
         {gen_server,start_link,4},{maps,map,2},{maps,remove,2}],
    Server = whereis(kernel_refc),
    true = is_pid(Server),
    put(server, Server),
    put(refs, #{}),
    Live = collect(live()),
    ok = contention(Server),
    put(refs, #{}),
    Direct = collect(direct()),
    Manifest = lists:sort([E || E = {F,_} <- Exports, F =/= module_info]),
    ok = file:write_file(filename:join(Dir, "oracle.etf"), term_to_binary({Manifest, Direct, Live})),
    io:format("ok oracle exports=~p callbacks=~p live=~p clients=~p kernel_SUITE:refc/1=ok~n",
              [length(Manifest), length(Direct), length(Live), clients()]).

collect(Calls) ->
    [{normalize(Call), outcome(Call)} || Call <- Calls].

outcome({M,F,A}) ->
    try apply(M,F,A) of
        Value -> {return, normalize(Value)}
    catch Class:Reason:Stack ->
        Frames = lists:takewhile(
            fun({Mod,_,_,_}) -> lists:member(Mod, [erlang,erts_internal,gen_server,kernel_refc,maps]) end,
            Stack),
        {Class,normalize(Reason),normalize(Frames)}
    end.

normalize(Pid) when is_pid(Pid), Pid =:= self() -> '$self';
normalize(Pid) when is_pid(Pid) ->
    Pid = get(server),
    '$server';
normalize(Ref) when is_reference(Ref) ->
    Refs = get(refs),
    Id = maps:get(Ref, Refs, map_size(Refs) + 1),
    put(refs, Refs#{Ref=>Id}),
    {'$ref',Id};
normalize(F) when is_function(F) ->
    Info = maps:from_list(erlang:fun_info(F)),
    case Info of
        #{type:=external,module:=erlang,name:=element,arity:=2} -> '$element';
        #{type:=local,module:=M,name:=Name,arity:=Arity,new_index:=Index,
          uniq:=Old,new_uniq:=Fingerprint,env:=Env} ->
            {'$local',M,Name,Arity,Index,Old,Fingerprint,normalize(Env)}
    end;
normalize(T) when is_tuple(T) -> list_to_tuple(normalize(tuple_to_list(T)));
normalize(M) when is_map(M) -> maps:from_list([{normalize(K),normalize(V)} || {K,V} <- maps:to_list(M)]);
normalize([H|T]) -> [normalize(H)|normalize(T)];
normalize(T) -> T.

live() ->
    Key = scheduler_wall_time,
    State = {sys,get_state,[kernel_refc]},
    Set = fun(B) -> {erlang,system_flag,[Key,B]} end,
    [{kernel_refc,start_link,[]}, State,
     {kernel_refc,Key,[bad]}, {erts_internal,system_flag_scheduler_wall_time,[bad]}, Set(bad),
     Set(false), {kernel_refc,Key,[true]}, State,
     Set(true), State, Set(false), State, Set(false), State, Set(false),
     {erts_internal,system_flag_scheduler_wall_time,[true]}, State,
     {kernel_refc,Key,[false]}, State].

direct() ->
    S = scheduler_wall_time,
    P = self(),
    Empty = #{S=>#{}},
    Down = {'DOWN',ref,process,P,normal},
    Call = fun(Msg,State) -> {kernel_refc,handle_call,[Msg,ignored,State]} end,
    Change = fun(B,Cnt) -> Call({S,P,B},#{S=>Cnt}) end,
    Info = fun(State) -> {kernel_refc,handle_info,[Down,State]} end,
    Element = fun erlang:element/2,
    [{kernel_refc,init,[bad]}, {kernel_refc,init,[[]]},
     {kernel_refc,handle_cast,[msg,opaque]}, {kernel_refc,handle_info,[msg,opaque]},
     {kernel_refc,terminate,[normal,opaque]}, {kernel_refc,code_change,[old,opaque,extra]},
     Call(msg,opaque), Call({S,P,bad},opaque), Call({S,P,true},bad),
     Call({S,P,false},#{}), Call({S,42,true},Empty),
     Change(false,#{}), Change(false,#{other=>{2,ref}}),
     Change(true,#{P=>{1 bsl 120,ref}}), Change(false,#{P=>{0,ref}}),
     Change(false,#{P=>{1.0,ref}}), Change(false,#{P=>{1,ref}}),
     Change(false,bad), Change(true,bad),
     Change(true,#{P=>bad}), Change(false,#{P=>bad}),
     Change(true,#{P=>{bad,ref}}), Change(false,#{P=>{bad,ref}}),
     Change(true,#{}), Change(true,#{other=>{2,ref}}),
     Info(Empty), Info(#{S=>#{P=>{2,ref}}}), Info(#{S=>#{P=>bad,other=>{2,ref}}}),
     Info(bad), Info(#{S=>bad}), Info(#{other=>#{P=>{1,ref}}}),
     Call({other,P,true},#{other=>#{}}),
     {maps,map,[bad,bad]}, {maps,map,[Element,bad]}, {maps,map,[Element,{1,{ok},bad}]},
     {maps,map,[Element,#{1=>{ok}}]}, {maps,map,[Element,#{1=>bad}]},
     {maps,map,[Element,{1,bad,none}]},
     {maps,map,[Element,{1,{ok},{2,{a,b},{3,bad,none}}}]},
     {kernel_refc,init,[[]]}].

clients() -> 12.

contention(Server) ->
    Tester = self(),
    S = scheduler_wall_time,
    Owner = fun() ->
        First = erlang:system_flag(S,true),
        true = erlang:system_flag(S,true),
        Tester ! {ready,self(),First},
        receive stop -> ok end
    end,
    Owners = [spawn_monitor(Owner) || _ <- lists:seq(1,clients())],
    Results = [receive {ready,P,B} -> B after 10000 -> error(timeout) end || {P,_} <- Owners],
    1 = length([false || false <- Results]),
    #{S:=Counts} = sys:get_state(kernel_refc),
    true = map_size(Counts) =:= clients(),
    Refs = [begin {2,R}=maps:get(P,Counts), true=is_reference(R), R end || {P,_} <- Owners],
    true = length(lists:usort(Refs)) =:= clients(),
    {monitors,Monitors} = process_info(Server,monitors),
    true = lists:sort(Monitors) =:= lists:sort([{process,P} || {P,_} <- Owners]),
    true = erlang:garbage_collect(Server),
    #{S:=Counts} = sys:get_state(kernel_refc),
    Live = resources(Server),
    [P ! stop || {P,_} <- Owners],
    [receive {'DOWN',R,process,P,normal} -> ok after 10000 -> error(timeout) end || {P,R} <- Owners],
    wait_empty(500),
    {monitors,[]} = process_info(Server,monitors),
    undefined = erlang:statistics(S),
    true = erlang:garbage_collect(Server),
    Drained = resources(Server),
    io:format("heap_total_stack_memory live=~p drained=~p~n",[Live,Drained]).

resources(Server) ->
    {memory,Memory} = process_info(Server,memory),
    {heap_size,Heap} = process_info(Server,heap_size),
    {total_heap_size,Total} = process_info(Server,total_heap_size),
    {stack_size,Stack} = process_info(Server,stack_size),
    {garbage_collection_info,[_|_]} = process_info(Server,garbage_collection_info),
    true = is_integer(Memory) andalso Memory > 0 andalso
           Heap > 0 andalso Total >= Heap andalso Stack >= 0,
    {Heap,Total,Stack,Memory}.

wait_empty(0) -> error(timeout);
wait_empty(N) ->
    case sys:get_state(kernel_refc) of
        #{scheduler_wall_time:=M} when map_size(M) =:= 0 -> ok;
        _ -> timer:sleep(10), wait_empty(N-1)
    end.
