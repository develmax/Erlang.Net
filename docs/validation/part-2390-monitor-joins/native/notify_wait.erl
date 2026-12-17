-module(notify_wait).
-export([run/2]).
run(P,R) when is_pid(P) ->
    V = stage(open,P,R,live),
    stage(close,P,R,V).
stage(_Mode,_Dest,_Key,dead) -> dead;
stage(open,P,R,live) ->
    P ! {first,R},
    M = erlang:monitor(process,P),
    receive
        {'DOWN',M,process,P,_} -> dead;
        {ready,R} -> erlang:demonitor(M,[flush]), live
    end;
stage(close,P,R,live) ->
    P ! {last,R},
    M = erlang:monitor(process,P),
    receive
        {'DOWN',M,process,P,_} -> dead;
        {finish,R} -> erlang:demonitor(M,[flush]), live
    end.
