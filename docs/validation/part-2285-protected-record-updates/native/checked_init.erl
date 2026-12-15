-module(checked_init).
-export([start/1,build/3]).
-record(ctx,{m,key,addr,arg,pid,state,server}).
start(#ctx{m=M,key=Key,addr=A,arg=Input}=C) ->
    process_flag(trap_exit,true),
    setup(),
    put(ready,false),
    try M:build(Key,A,Input) of
        {ok,P,S} when is_pid(P) ->
            link(P),
            put(child,P),
            Server=whereis(init_server),
            link(Server),
            save(Key,A,M,self()),
            {done,C#ctx{pid=P,state=S,server=Server}};
        {err,R} -> {stop,{failure,R}}
    catch
        Class:R when Class /= error -> {stop,{failure,R}}
    end.
setup() -> put(ready,true).
save(K,A,M,P) -> put(saved,{K,A,M,P}).
build(_,_,raise) -> error(problem);
build(_,_,quit) -> exit(closed);
build(_,_,V) -> V.
