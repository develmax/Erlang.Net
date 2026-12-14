-module(receiver_site).
-export([second/1,third/1,unsafe/1,twice/1,combine/5, fold/1, open/3]).
second([A,B,C,D,E,F]) -> combine(B,<<A/binary,C/binary>>,D,E,F).
third([A,B,C,D,E,F]) -> combine(B,C,<<D/binary,A/binary>>,E,F).
unsafe([A,B,C,D,E,F]) -> combine(B,C,D,<<E/binary,A/binary>>,F).
twice([A,B,C,D,E,F]) -> combine(B,<<A/binary,A/binary>>,D,E,{C,F}).
combine(A,B,C,D,E) -> {A,B,C,D,E}.
fold(Map) -> loop(Map,[foo,bar],initial()).
initial() -> #{foo => #{},bar => #{}}.
loop(_,[],S) -> S;
loop(Input,[K|Ks],Acc) ->
    P=maps:filtermap(fun(A,B) -> {true,{A,B}} end,maps:get(K,Input,#{})),
    Next=Acc#{K=>maps:merge(maps:get(K,Acc),P)},
    loop(Input,Ks,Next).
open(_,[],S) -> S;
open(Input,[K|Ks],Acc) ->
    P=maps:filtermap(fun(A,B) -> {true,{A,B}} end,maps:get(K,Input,#{})),
    Next=Acc#{K=>maps:merge(maps:get(K,Acc),P)},
    open(Input,Ks,Next).
