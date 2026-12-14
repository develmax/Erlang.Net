-module(mail_projection).
-export([select/2, query/2, notify/3, project/2]).
select(point,{X,_}) -> X;
select(left,X) -> X;
select(mid,X) -> X;
select(right,X) -> X.
query(N,{P,_,_}) ->
    P ! {ask,N,self()},
    receive {answer,X} -> X end.
notify(K,V,{P,R,_}) ->
    R ! ready,
    P ! {result,K,V},
    ok.
project(Xs,Env) -> [combine(X,Env)
                   || X <- Xs].
combine(X,Y) -> {X,Y}.
