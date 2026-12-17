-module(setup_delivery).
-record(cfg,{name,limit}).
-record(s,{child,config,channel}).
-export([run/3]).
run(P,C,K) ->
    tell(P,{ready,self()}),
    process_flag(trap_exit,true),
    Group = case group_leader() == whereis(init) of
        true -> init;
        false -> group_leader()
    end,
    install(self(),self()),
    Name=C#cfg.name,
    install(key,{{mail,Name},self()}),
    State=#s{config=C,channel=Group},
    case start(State,K) of
        {ok,Pid} ->
            ok=check(C#cfg.limit),
            tell(P,{started,Name,{ok,self()}}),
            loop(P,State#s{child=Pid});
        {error,R} ->
            tell(P,{started,Name,{error,R}}),
            exit(R);
        Other ->
            tell(P,{started,Name,{error,Other}}),
            exit(Other)
    end.
tell(P,T) -> P ! T.
install(A,B) -> put(A,B).
start(_,K) -> K.
check(_) -> ok.
loop(P,S) -> {P,S}.
