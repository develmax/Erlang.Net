-module(late_fields).
-export([start/1,close/2,notify/2,emit/1,run/3,shared/2,setup/1]).
-record(config,{ignored=[],owner,mode}).
setup({A,B,Options}) ->
    run(A,B,#config{owner=A,mode=proplists:get_value(mode,Options,normal)}).
start({A,B,Options}) ->
    run(A,B,{config,[],A,proplists:get_value(mode,Options,normal)}).
run(X,Y,Z) -> {X,Y,Z}.
close(_,{info,Logs,_,_}) ->
    lists:foreach(fun(I) -> self() ! {seen,I} end,Logs),
    done.
notify(P,{info,Logs,_,_}) ->
    lists:foreach(fun(I) -> P ! {sent,I} end,Logs),
    done.
emit({info,Logs,_,_}) ->
    lists:foreach(fun(I) -> self() ! {got,I} end,Logs),
    done.
shared(_,{info,Logs,_,_}) ->
    lists:foreach(fun(I) -> self() ! {same,I,Logs} end,Logs),
    done.
