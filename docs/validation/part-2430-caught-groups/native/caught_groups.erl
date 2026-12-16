-module(caught_groups).
-export([run/7,acquire/5,open/3,begin_op/2,effect/3]).
run(Tag,From,T,M,A,P,L) ->
    case catch acquire(T,M,A,P,L) of
        {ready,Pid,State} ->
            From ! {Tag,{ready,self()}},
            loop(From,Pid,M,State);
        E -> From ! {Tag,E}
    end.
loop(F,P,M,S) -> {F,P,M,S}.
acquire(T,M,A,P,L) ->
    case open(T,M,A) of
        {ready,Pid,State} ->
            link(Pid),
            case caught_groups:effect(P,T,L) of
                pass -> {ready,Pid,State};
                E -> unlink(Pid),E
            end;
        Err -> Err
    end.
open(T,M,A) ->
    case catch M:begin_op(T,A) of
        {ready,Pid} -> {ready,Pid,[]};
        {ready,Pid,S} -> {ready,Pid,S};
        {bad,R} -> {bad,{R,{M,begin_op,[T,A]}}};
        {'EXIT',normal} -> {bad,{{'EXIT',normal},{M,begin_op,[T,A]}}};
        Other -> {bad,{wrong,{{M,begin_op,[T,A]},Other}}}
    end.
begin_op(stop,_) -> exit(normal);
begin_op(_,X) -> X.
effect(X,_,_) -> X.
