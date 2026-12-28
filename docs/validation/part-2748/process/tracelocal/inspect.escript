#!/usr/bin/env escript
-mode(compile).

main([Directory,Path,Mode]) ->
    L=beam_fixture_local,
    C=beam_fixture_closure,
    {module,L}=load(Directory,L,L),
    {module,C}=load(Directory,C,C),
    {P,Ref}=spawn_monitor(fun worker/0),
    try
        1=erlang:trace(P,true,[call]),
        Loop={L,loop,2},
        Run={L,run,0},
        LocalAll={L,'_','_'},
        Helper={C,'-make/1-fun-0-',2},
        Export={C,make,1},
        F=fun() -> L:run() end,
        Old=C:make(5),
        E=fun() -> Old(7) end,
        Global=[global],
        Local=[local],
        Ret=[{'_',[],[{return_trace}]}],
        Ex=[{'_',[],[{exception_trace}]}],
        Observe=fun(K,MFA,V,Flags,Call) ->
            Outcome=try erlang:trace_pattern(MFA,V,Flags) catch error:R -> {error,R} end,
            row(P,K,MFA,Outcome,Call)
        end,
        Before=[
            row(P,initial,Loop,none,F),
            Observe(options,Loop,true,[global,local],F),
            Observe(local,Loop,true,Local,F),
            Observe(remove_global,Loop,false,Global,F),
            Observe(global_private,Loop,true,Global,F),
            Observe(return_trace,Loop,Ret,Local,F),
            Observe(disable,Loop,false,Local,F),
            Observe(public,Run,true,Local,F),
            Observe(global,Run,true,Global,F),
            Observe(remove_local,Run,false,Local,F),
            Observe(clear,Run,false,Global,F),
            wildcard(P,LocalAll,Run,true,F),
            wildcard(P,LocalAll,Run,false,F),
            Observe(arity,Helper,true,Local,E),
            Observe(exception_return,Helper,Ex,Local,E),
            row(P,exception,Helper,none,fun() -> Old(invalid) end),
            Observe(export,Export,true,Local,fun() -> C:run() end)
        ],
        File=case Mode of "same" -> C; "changed" -> beam_fixture_closure_changed677 end,
        {module,C}=load(Directory,C,File),
        New=C:make(11),
        N=fun() -> New(7) end,
        After=[
            row(P,old_before,Helper,none,E),
            row(P,new_before,Helper,none,N),
            row(P,export_before,Export,none,fun() -> C:run() end),
            Observe(new_install,Helper,true,Local,N),
            row(P,old_after,Helper,none,E),
            Observe(new_remove,Helper,false,Local,N),
            row(P,old_final,Helper,none,E)
        ],
        1=erlang:trace(P,false,[call]),
        Rows=Before++After,
        ok=file:write_file(Path,term_to_binary(Rows)),
        ok=verify(Mode,Rows),
        io:format("captured ~B~n",[length(Rows)])
    after
        P ! stop,
        receive {'DOWN',Ref,process,P,normal} -> ok after 5000 -> error(worker) end
    end.

load(Directory,Module,File) ->
    Path=filename:join(Directory,atom_to_list(File)++".beam"),
    {ok,B}=file:read_file(Path),
    code:load_binary(Module,Path,B).

wildcard(P,Pattern,Observed,On,Call) ->
    Result=erlang:trace_pattern(Pattern,On,[local]),
    row(P,{wildcard,On},Observed,Result,Call).

worker() ->
    receive
        stop -> ok;
        {invoke,Observer,Task} ->
            Value=try {ok,Task()} catch Class:Reason -> {Class,Reason} end,
            Observer ! {result,self(),Value},
            worker()
    end.

row(P,Key,MFA,Outcome,Task) ->
    Info={erlang:trace_info(MFA,traced),erlang:trace_info(MFA,match_spec)},
    P ! {invoke,self(),Task},
    Result=receive {result,P,V}->V after 5000->error({timeout,Key}) end,
    Ref=erlang:trace_delivered(P),
    Events=gather(P,Ref,[]),
    Row={Key,Outcome,Info,Result,Events},
    io:format("~w~n",[Row]),
    Row.

gather(P,Ref,Acc) ->
    receive
        {trace_delivered,P,Ref} -> lists:reverse(Acc);
        {trace,P,call,Call} -> gather(P,Ref,[{call,Call}|Acc]);
        {trace,P,return_from,MFA,V} -> gather(P,Ref,[{return_from,MFA,V}|Acc]);
        {trace,P,exception_from,MFA,V} -> gather(P,Ref,[{exception_from,MFA,V}|Acc])
    after 5000 -> error(delivery) end.

verify(Mode,Rows) ->
    L=beam_fixture_local,
    C=beam_fixture_closure,
    Loop={L,loop,2},
    Helper={C,'-make/1-fun-0-',2},
    Ret=[{'_',[],[{return_trace}]}],
    Ex=[{'_',[],[{exception_trace}]}],
    Untouched={{traced,false},{match_spec,false}},
    Local={{traced,local},{match_spec,[]}},
    Global={{traced,global},{match_spec,[]}},
    Return={{traced,local},{match_spec,Ret}},
    Exception={{traced,local},{match_spec,Ex}},
    Result={ok,[1,2,3]},
    Worker={ok,Result},
    Calls=[{call,{L,loop,[3,[]]}},{call,{L,loop,[2,[3]]}},
           {call,{L,loop,[1,[2,3]]}},{call,{L,loop,[0,[1,2,3]]}}],
    Entry={call,{L,run,[]}},
    Old={call,{C,'-make/1-fun-0-',[7,5]}},
    New={call,{C,'-make/1-fun-0-',[7,11]}},
    Value={return_from,Helper,12},
    Reload=case Mode of "same" -> [Old]; "changed" -> [] end,
    Expected=[
        {initial,none,Untouched,Worker,[]},
        {options,{error,badarg},Untouched,Worker,[]},
        {local,1,Local,Worker,Calls},
        {remove_global,0,Local,Worker,Calls},
        {global_private,0,Untouched,Worker,[]},
        {return_trace,1,Return,Worker,Calls++lists:duplicate(4,{return_from,Loop,Result})},
        {disable,1,Untouched,Worker,[]},
        {public,1,Local,Worker,[Entry]},
        {global,1,Global,Worker,[Entry]},
        {remove_local,1,Global,Worker,[Entry]},
        {clear,1,Untouched,Worker,[]},
        {{wildcard,true},4,Local,Worker,[Entry|Calls]},
        {{wildcard,false},4,Untouched,Worker,[]},
        {arity,1,Local,{ok,12},[Old]},
        {exception_return,1,Exception,{ok,12},[Old,Value]},
        {exception,none,Exception,{error,badarith},
            [{call,{C,'-make/1-fun-0-',[invalid,5]}},{exception_from,Helper,{error,badarith}}]},
        {export,1,Local,{ok,{ok,12,true}},[{call,{C,make,[5]}},Old,Value]},
        {old_before,none,Untouched,{ok,12},[]},
        {new_before,none,Untouched,{ok,18},[]},
        {export_before,none,Untouched,{ok,{ok,12,true}},[]},
        {new_install,1,Local,{ok,18},[New]},
        {old_after,none,Local,{ok,12},Reload},
        {new_remove,1,Untouched,{ok,18},[]},
        {old_final,none,Untouched,{ok,12},[]}
    ],
    case [{A,B} || {A,B}<-lists:zip(Expected,Rows), A=/=B] of
        [] -> ok;
        Errors -> error({mismatched,Errors})
    end.
