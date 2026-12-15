-module(routed_effects).
-export([route/2]).
route({left,K,P,R},S) when is_atom(K), is_pid(P) ->
    {A,T}=pair(K,S),
    P ! {got,left,A,R},
    finish(T);
route({right,K,P,R},S) when is_atom(K), is_pid(P) ->
    {A,T}=other(K,S),
    P ! {got,right,A,R},
    finish(T);
route({record,{K,B},P,R},S) when is_atom(K), is_boolean(B), is_pid(P) ->
    T=update(K,B,S),
    P ! {got,record,done,R},
    finish(T);
route({long,K,P,X,R},S) when is_atom(K), is_pid(P) ->
    T=all(K,P,X,R,S),
    finish(T);
route({note,K,X,Y},S) ->
    note(K,X,Y),
    finish(S);
route(_Other,S) -> finish(S).
pair(K,S) -> put(first,K), {K,[K|S]}.
other(K,S) -> put(second,K), {ok,[other|S]}.
update(K,B,S) -> put(K,B), [B|S].
all(K,P,X,R,S) -> put(K,{P,X,R}), [X|S].
note(K,X,Y) -> put(K,{X,Y}).
finish(S) -> lists:reverse(S).
