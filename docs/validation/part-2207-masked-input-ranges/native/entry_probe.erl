-module(entry_probe).
-export([bits/1,public/1,mixed/2,check/1,send/1,build/3,share/2,cross/2,keep/1,make/1,pass/2,known/1,unknown/2]).
bits(X) -> select(X band 32).
select(0) -> a; select(32) -> b.
public(0) -> a; public(32) -> b.
mixed(1,X) -> loose(X band 32);
mixed(_,X) -> loose(X).
loose(0) -> a; loose(32) -> b.
check(L) -> lists:all(fun({_,X}) -> is_integer(X); (_) -> false end,L).
send(L) -> lists:foreach(fun(P) -> exit(P,normal) end,L).
build(A,B,C) -> pair({left,A},{right,B,C}).
share(A,B) -> pair({left,A},{right,A,B}).
cross(A,B) -> pair({left,B},{right,A}).
pair(A,B) -> {B,A}.
keep(X) -> lists:filter(fun erlang:is_atom/1,X).
make(X) -> pick(keep(X),X).
pick([],X) -> [all|X]; pick(_,X) -> X.
pass(T,V) -> store(T,V).
store(X,[]) -> {empty,X}; store(_,V) -> V.
known(X) -> field(X+2).
field(N) -> <<3,4,N:16>>.
unknown(K,V) -> case K of a -> open(V+2); b -> open(V) end.
open(N) -> <<3,4,N:16>>.
