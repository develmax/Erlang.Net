-module(map_loop).
-export([start/1,unsafe/2,open/1,escape/0]).
start(N) -> loop(N, #{items=>[],count=>0}).
loop(0,M) -> finish(M);
loop(N,M) -> loop(N-1,add(M,N)).
add(#{items:=L,count:=C}=M,N) -> M#{items=>[N|L],count=>C+1}.
finish(#{items:=L,count:=C}) -> lists:foreach(fun(X) -> abs(X) end,lists:reverse(L,seq(C))).
seq(0) -> [];
seq(C) -> lists:seq(1,C).
unsafe(0,M) -> mixed(M);
unsafe(N,_) -> unsafe(N-1,#{items=>[],count=>0}).
mixed(#{items:=L,count:=C}) -> {L,C}.
open(#{items:=L,count:=C}) -> {C,L}.
escape() -> fun captured/1.
captured(#{items:=L,count:=C}) -> [C|L].
