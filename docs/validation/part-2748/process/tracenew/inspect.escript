#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,trace_spawn_guest}=code:load_abs(filename:join(Dir,"trace_spawn_guest")),
    S=fun() -> spawn_monitor(fun hold/0) end,
    {Target,Ref}=S(),
    {T,TR}=S(),
    Context=fun(Key,Value) ->
        io:format("~p ~p ~p~n",[Key,Value,obs([Target],T)]),
        {Key,Value,obs([Target],T)}
    end,
    Rows=[
        Context(initial,none),
        Context(only_arity,set_trace(new,true,[arity])),
        Context(reset_arity,set_trace(new,false,[arity])),
        Context(initialize,set_trace(new,true,[call,{tracer,T}])),
        Context(add,set_trace(new_processes,true,[arity])),
        Context(modify,set_trace(new_processes,true,[send,{tracer,T}])),
        Context(remove_send,set_trace(new_processes,false,[send])),
        Context(remove_call,set_trace(new,true,[call])),
        Context(remaining,set_trace(new_processes,false,[arity])),
        Context(explicit_enable,set_trace(new_processes,true,[call,arity])),
        Context(explicit_remove,set_trace(new,false,[arity,{tracer,T}])),
        Context(enable,set_trace(new_processes,true,[call,arity,{tracer,T}]))
    ],
    {P,M}=S(),
    Physical=fun(Key,Value) ->
        O=obs([Target,P],T),
        io:format("~p ~p ~p~n",[Key,Value,O]),
        {Key,Value,O}
    end,
    Inherited=Physical(spawned,none),
    Change=Physical(replace,set_trace(new,true,[call])),
    Stop=Physical(clear,set_trace(new_processes,false,[call,arity])),
    T ! done,
    receive {'DOWN',TR,process,T,normal} -> ok after 5000 -> error(tracer) end,
    Dead=Physical(dead,none),
    Lost=Physical(old,set_trace(new_processes,true,[call,{tracer,T}])),
    _=set_trace(new,false,[call,arity]),
    P ! done,Target ! done,
    receive {'DOWN',M,process,P,normal}->ok after 5000->error(first_child) end,
    receive {'DOWN',Ref,process,Target,normal}->ok after 5000->error(original) end,
    Event=event(),
    Sessions=sessions(),
    Result={Rows,Inherited,Change,Stop,Dead,Lost,Event,Sessions},
    ok=file:write_file(Path,term_to_binary(Result)),
    ok=verify(Result),
    io:format("done ~p ~p~n",[Event,Sessions]).

verify({Rows,Inherited,Change,Stop,Dead,Lost,Event,Sessions}) ->
    Plain={[],[],{trace,0}},
    Held={[arity,call],other,{trace,33792}},
    Before=[Plain],
    Existing=[Plain,Held],
    Ended=[Plain,Plain],
    State=fun(Key,Value,Flags,Tracer,Actors) ->
        {Key,Value,{[{new,Flags,Tracer},{new_processes,Flags,Tracer},{new_ports,[],[]}],Actors}}
    end,
    Rows=[State(Key,Value,Flags,Tracer,Before) || {Key,Value,Flags,Tracer} <- [
        {initial,none,[],[]},
        {only_arity,0,[arity],caller},
        {reset_arity,0,[],[]},
        {initialize,0,[call],other},
        {add,0,[arity,call],caller},
        {modify,0,[arity,call,send],other},
        {remove_send,0,[],[]},
        {remove_call,0,[call],caller},
        {remaining,0,[],[]},
        {explicit_enable,0,[arity,call],caller},
        {explicit_remove,0,[call],other},
        {enable,0,[arity,call],other}
    ]],
    Inherited=State(spawned,none,[arity,call],other,Existing),
    Change=State(replace,0,[arity,call],caller,Existing),
    Stop=State(clear,0,[],[],Existing),
    Dead=State(dead,none,[],[],Ended),
    Lost=State(old,0,[],[],Ended),
    {trace_spawn_guest,ping,[hello]}=Event,
    F={flags,[arity,call]},
    {0,F,F,{session,[{handoff,0}]},F,{flags,[]}}=Sessions,
    ok.

hold() -> receive done -> ok end.

try_call(F) ->
    try F() catch error:R -> {error,R} end.

set_trace(K,A,F) -> try_call(fun() -> erlang:trace(K,A,F) end).

info(X,K,T) ->
    case try_call(fun() -> erlang:trace_info(X,K) end) of
        {tracer,T} -> other;
        {tracer,P} when P=:=self() -> caller;
        {K,V} -> V;
        V -> V
    end.

obs(Actors,T) ->
    Defaults=[{X,info(X,flags,T),info(X,tracer,T)}||X<-[new,new_processes,new_ports]],
    Existing=[{info(P,flags,T),info(P,tracer,T),process_info(P,trace)}||P<-Actors],
    {Defaults,Existing}.

event() ->
    MFA={trace_spawn_guest,ping,1},
    1=erlang:trace_pattern(MFA,true,[global]),
    0=set_trace(new,true,[call]),
    {P,M}=spawn_monitor(trace_spawn_guest,start,[self()]),
    receive ready -> ok after 5000 -> error(not_ready) end,
    0=set_trace(new,false,[call]),
    P ! send,
    Event=receive {trace,P,call,Value} -> Value after 5000 -> error(no_trace) end,
    receive {answer,P,hello} -> ok after 5000 -> error(answer) end,
    receive {'DOWN',M,process,P,normal}->ok after 5000 -> error(down) end,
    1=erlang:trace_pattern(MFA,false,[global]),
    Event.

sessions() ->
    try_call(fun() ->
        S=erts_internal:trace_session_create(handoff,self(),[]),
        try
            A=erts_internal:trace(S,new_processes,true,[call,arity]),
            B=erts_internal:trace_info(S,new_processes,flags),
            C=erts_internal:trace_info(S,new,flags),
            D=erts_internal:trace_info(any,new_processes,session),
            {P,M}=spawn_monitor(fun hold/0),
            E=erts_internal:trace_info(S,P,flags),
            F=erlang:trace_info(P,flags),
            P ! done,
            receive {'DOWN',M,process,P,normal} -> ok after 5000 -> error(child) end,
            {A,B,C,D,E,F}
        after erts_internal:trace_session_destroy(S) end
    end).
