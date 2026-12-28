#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,scheduler_SUITE}=code:load_abs(filename:join(Dir,"scheduler_SUITE")),
    {ok,{scheduler,[{imports,Imports},{exports,Exports}]}}=beam_lib:chunks(code:which(scheduler),[imports,exports]),
    [{erlang,'*',2},{erlang,'+',2},{erlang,'++',2},{erlang,'-',2},{erlang,error,1},
     {erlang,float_to_list,2},{erlang,get_module_info,1},{erlang,get_module_info,2},
     {erlang,min,2},{erlang,statistics,1},{erlang,system_flag,2},{erlang,system_info,1},
     {lists,filter,2},{lists,foldl,3},{lists,map,2},{lists,reverse,1},{lists,sort,1}]=Imports,
    API=[X || {F,_}=X<-Exports,F=/=module_info],
    [basic,utilization_disable,weighted_utilization]=Suite=scheduler_SUITE:all(),
    Rows=[{Args,outcome(Args)}||Args<-inputs()],
    ok=retired(200),
    undefined=scheduler:get_sample(),
    ok=file:write_file(Path,term_to_binary({API,Rows,Suite})),
    [begin ok=child(fun()->apply(scheduler_SUITE,F,[[]]) end), ok=retired(200) end||F<-Suite],
    ok=child(fun live/0),
    ok=retired(200),
    io:format("ok otp exports=~B vectors=~B errors=~B suite=~B~n",
              [length(API),length(Rows),length([error || {_,{error,_,_}}<-Rows]),length(Suite)]).

retired(0) -> error(still_enabled);
retired(N) ->
    case scheduler:get_sample_all() of
        undefined -> ok;
        {scheduler_wall_time_all,_} -> receive after 5 -> retired(N-1) end
    end.

outcome(Args) ->
    case child(fun()->
        try apply(scheduler,utilization,Args) of
            R -> {return,R}
        catch Class:Reason -> {Class,Reason} end
    end) of
        {return,_}=Result -> Result;
        {error,Why} ->
            {Pid,Ref}=spawn_monitor(scheduler,utilization,Args),
            receive
                {'DOWN',Ref,process,Pid,{Why,Stack}} -> {error,Why,Stack};
                {'DOWN',Ref,process,Pid,Other} -> error({unexpected,Args,Other})
            after 5000 -> error({timeout,Args})
            end
    end.

child(Fun) ->
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->Parent!{self(),Fun()} end),
    receive
        {Pid,Value} ->
            receive {'DOWN',Ref,process,Pid,normal}->Value after 1000->error(exit_timeout) end;
        {'DOWN',Ref,process,Pid,Why} -> error({failed,Why})
    after 10000 -> error(timeout)
    end.

live() ->
    undefined=scheduler:get_sample_all(),
    self()!sentinel,
    [{total,_,_}|_]=scheduler:utilization(1),
    receive sentinel -> ok after 0 -> error(lost_mail) end,
    undefined=scheduler:get_sample(),
    {scheduler_wall_time_all,_}=S=scheduler:sample_all(),
    [{total,_,_}|_]=scheduler:utilization(S),
    true=erlang:system_flag(scheduler_wall_time,false),
    undefined=scheduler:get_sample(),
    try scheduler:utilization(4294968) of
        _ -> error(timeout_accepted)
    catch error:timeout_value -> ok end,
    {scheduler_wall_time,_}=scheduler:get_sample(),
    ok.

inputs() ->
    T=fun(Rows)->{scheduler_wall_time,Rows} end,
    A=fun(Rows)->{scheduler_wall_time_all,Rows} end,
    N={normal,1,0,0}, C={cpu,2,0,0}, D={io,3,0,0},
    N1={normal,1,100,100}, C1={cpu,2,50,100}, D1={io,3,100,100},
    Ratio=fun(X,Y)->[T([N]),T([{normal,1,X,Y}])] end,
    Big=1 bsl 120,
    Invalid=[[X]||X<-[0,-1,1.0,undefined,{other,[]},[],<<1>>,4294968,Big]],
    Ordinary=[
        [T([]),T([])], [T([N,C]),T([N1,C1])], [A([N,C,D]),A([N1,C1,D1])],
        [A([N,C,D]),T([N1,C1])], [T([N,C]),A([N1,C1,D1])],
        [A([D]),A([D1])], [A([D,N,C]),A([D1,N1,C1])],
        [T([N1,C1]),T([N,C])], [T([N,C]),T([C1,N1])],
        [T([N,N]),T([N1,N1])], [T([N,C]),T([N1,{cpu,2,17,70}])],
        [T([N,{normal,2,0,0}]),T([N1,{normal,2,1,1000000}])],
        [T([N]),T([{normal,1.0,1,1}])], [T([N]),T([{cpu,1,1,1}])],
        [T([N]),T([bad])], [T([bad]),T([N])], [T([bad]),T([bad])],
        [{odd,[N]},{odd,[N1]}], [{{k,2},[]},{{k,2},[]}],
        [T([{cpu,#{a=>1},2,3}]),T([{cpu,#{a=>1},5,7}])],
        [T([{cpu,x,2,3}]),T([{cpu,x,5,7}])],
        [T([N,N,N,N]),T([N1,N1,N1,N1])],
        [T(lists:duplicate(40,N)),T(lists:duplicate(40,N1))]
    ],
    Numeric=[Ratio(X,Y)||{X,Y}<-[{0,0},{1,0},{1,0.0},{1,-0.0},{0,-1},{-0.0,1},{0.0,3},
        {1,3},{2,3},{5,4},{-1,8},{1,-8},{-1,-8},{1.25,1.75},{Big,Big*3},{Big+19,Big-17},
        {1,2000},{3,2000},{5,2000},{1999,2000},{-5,2000},{1,10000000},
        {1.0e305,1},{1.0e307,1},{1 bsl 2000,100}]],
    Errors=[
        [x,y],[[],[]],[T([]),x],[T([]),{x,[]}],[{1,[]},{1.0,[]}],
        [T(x),T(y)],[T([]),T([N])],[T([N]),T([])],[T([N,N]),T([N])],
        [T([N,N,N]),T([N,N])],[T([N|tail]),T([N])],[T([N]),T([N|tail])],
        [T([bad|tail]),T([N])],[T([N]),A(oops)],[A([N|tail]),T([])],[T([]),A([D|tail])],
        [T([{unknown,1,1,1}]),T([{unknown,1,4,7}])],
        [T([N,{unknown,1,1,1}]),T([N1,{unknown,1,3,7}])],
        Ratio(no,1),Ratio(5,x),[T([N,N]),T([N1,{normal,1,1,xx}])],
        [T([N,N,N]),T([N1,N1,{normal,1,[],1}])]
    ],
    Invalid++Ordinary++Numeric++Errors.
