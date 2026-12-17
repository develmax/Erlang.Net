-module(mail_columns).
-export([run/2,send/4,stop/2]).
run(State,Type) ->
    R=make_ref(),
    P=spawn_link(mail_columns,send,[R,State,self(),Type]),
    loop(P,R,State,Type).
send(R,S,From,T) -> From ! {R,{S,T}}.
loop(P,R,S,T) ->
    receive
        X when element(1,X) =:= trace ->
            _=log(X,S),
            loop(P,R,S,T);
        {R,V} -> V;
        {gone,P,E} -> {failed,E};
        {kind,From} ->
            From ! {info,T},
            loop(P,R,S,T);
        M ->
            U=update(M,S),
            loop(P,R,U,T)
    end.
stop(P,S) ->
    receive
        X when element(1,X) =:= trace ->
            _=log(X,S),
            stop(P,S);
        {gone,P,_} -> done;
        M ->
            U=update(M,S),
            stop(P,U)
    end.
log(X,S) -> S ! {log,X}.
update({set,S},_) -> S;
update(_,S) -> S.
