#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Dir]) ->
    trace_sessions = ets:new(trace_sessions, [public, named_table]),
    [{module, Mod} = code:load_abs(filename:join(Dir, atom_to_list(Mod))) ||
        Mod <- [trace_sessions, match_spec_SUITE, tcw_echo]],
    {Pid, Monitor} = spawn_monitor(fun() -> ok = match_spec_SUITE:trace_control_word([]) end),
    receive
        {'DOWN', Monitor, process, Pid, Why} -> normal = Why
    after 60000 -> error(suite_timeout)
    end,
    0 = read(),
    Cases = [{F,A,attempt(F,A),read()} || {F,A} <- direct()],
    0 = read(),
    Scenarios = [{Pattern, Inputs, live(Pattern, Inputs), read()} || {Pattern, Inputs} <- actions()],
    0 = read(),
    ok = file:write_file(filename:join(Dir,"oracle.etf"), term_to_binary({Cases,Scenarios})),
    io:format("ok oracle calls=~p patterns=~p messages=~p match_spec_SUITE:trace_control_word/1=ok~n",
              [length(Cases),length(Scenarios),lists:sum([length(Ms) || {_,_,Ms,_} <- Scenarios])]).

read() -> erlang:system_info(trace_control_word).

attempt(F, A) ->
    try apply(erlang,F,A) of
        Result -> {return,Result}
    catch Class:Reason:Stack -> {Class,Reason,[hd(Stack)]}
    end.

direct() ->
    Key = trace_control_word,
    S = fun(Value) -> {system_flag,[Key,Value]} end,
    Q = {system_info,[Key]},
    M = fun(Guards,Body) -> {match_spec_test,[[],[{'_',Guards,Body}],trace]} end,
    [Q] ++ [S(1 bsl B) || B <- lists:seq(0,32)]
    ++ [S(V) || V <- [16#ffffffff, 1 bsl 128, -1, -(1 bsl 128), 0.0, 1.0, true, bad, [], [0], #{}, {}, <<>>]]
    ++ [{system_flag,[K,V]} || {K,V} <- [{unknown_control,1},{0,bad},{[],false},
              {time_offset,bad},{scheduling_statistics,bad},{scheduler_wall_time,bad},
              {dirty_cpu_schedulers_online,bad},{debug_flags,[]}]]
    ++ [Q,S(17)]
    ++ [M([], [{message,Expr}]) || Expr <- [{get_tcw},{set_tcw,0},{set_tcw,16#ffffffff},{set_tcw,-1},
        {set_tcw,16#100000000},{set_tcw,true},{set_tcw,1.0},{set_tcw,[]},{'div',1,0},
        {{{get_tcw},{set_tcw,42},{set_tcw,-1},{get_tcw}}}]]
    ++ [M([{set_tcw,1}],[]), M([{'=:=',{get_tcw},17}],[{message,match}]),
        M([{'=:=',{get_tcw},18}],[{message,miss}]), M([],[{set_tcw,1},{message,{get_tcw}}]),
        M([],[{set_tcw,-1}]), M([],[{set_tcw,-1},{message,{get_tcw}}]),
        M([],[{get_tcw,1}]), M([],[{set_tcw}]),
        {match_spec_test,[[],[{'_',[],[{get_tcw}]}],table]},
        {match_spec_test,[[],[{'_',[],[{set_tcw,1}]}],table]}, Q, S(0), Q].

actions() ->
    High = 1 bsl 31,
    [{[{[start],[],[{message,{set_tcw,17}}]},
       {[stop],[],[{message,{set_tcw,0}}]},
       {[high],[],[{message,{set_tcw,High}}]},
       {['_'],[{'>',{get_tcw},0}],[{set_tcw,{'+',1,{get_tcw}}},{message,{get_tcw}}]}],
      [a,start,b,c,high,d,stop,e]},
     {[{[start],[],[{message,{set_tcw,16#ffffffff}}]},
       {[bad],[],[{message,{set_tcw,-1}}]},
       {[big],[],[{message,{set_tcw,16#100000000}}]},
       {[read],[],[{message,{get_tcw}}]},
       {[stop],[],[{message,{set_tcw,0}}]}],
      [start,bad,read,big,read,stop]},
     {[{'_',[],[{message,{{{get_tcw},{set_tcw,3},{get_tcw},{set_tcw,7}}}}]}], [a,b]},
     {[{'_',[],[{message,{set_tcw,0}}]}], [reset]}].

live(Pattern, Inputs) ->
    Parent = self(),
    {Worker, Monitor} = spawn_monitor(fun() ->
        receive go ->
            [X = tcw_echo:echo(X) || X <- Inputs],
            Parent ! done,
            receive stop -> ok end
        end
    end),
    1 = erlang:trace_pattern({tcw_echo,echo,1}, Pattern, [global]),
    1 = erlang:trace(Worker,true,[call]),
    Worker ! go,
    receive done -> ok after 5000 -> error(worker_timeout) end,
    Barrier = erlang:trace_delivered(Worker),
    receive {trace_delivered,Worker,Barrier} -> ok after 5000 -> error(barrier_timeout) end,
    Worker ! stop,
    receive {'DOWN',Monitor,process,Worker,Why} -> normal = Why after 5000 -> error(worker_exit_timeout) end,
    1 = erlang:trace_pattern({tcw_echo,echo,1},false,[global]),
    collect(Worker).

collect(Worker) ->
    receive
        Message when element(1,Message) =:= trace, element(2,Message) =:= Worker ->
            [setelement(2,Message,'$worker')|collect(Worker)];
        Other -> error({unexpected,Other})
    after 0 -> []
    end.
