-module(stack_calls).
-export([start/2, other/2]).
-compile({inline,[{read,1},{join,1}]}).
start(S,V) -> enter(a,m,S,V,key,tail,rest).
other(S,V) -> choice(a,m,S,V,key,tail,rest).
enter(_,K,S,V,A,B,C) ->
    [_|R]=S,
    N=read(V),
    finish(hd(R),K,R,N,A,B,C).
choice(_,K,S,V,A,B,C) ->
    [_|R]=S,
    N=join(V),
    finish(hd(R),K,R,N,A,B,C).
read([X,Y|R]) -> [begin build(Y,X) end|R].
join([X,Y|R]) -> [begin {pair,{Y,X},[X]} end|R].
build(fail,_) -> error(invalid);
build(A,B) -> {got,A,B}.
finish(H,K,S,V,A,B,C) -> {H,K,S,V,A,B,C}.
