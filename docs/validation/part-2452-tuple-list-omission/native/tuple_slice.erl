-module(tuple_slice).
-export([run/1,many/1,open/1,escape/0]).
many({k0,_,_}=T) -> broad(T);
many({k1,_,_}=T) -> broad(T);
many({k2,_,_}=T) -> broad(T);
many({k3,_,_}=T) -> broad(T);
many({k4,_,_}=T) -> broad(T);
many({k5,_,_}=T) -> broad(T);
many({k6,_,_}=T) -> broad(T);
many({k7,_,_}=T) -> broad(T);
many({k8,_,_}=T) -> broad(T);
many({k9,_,_}=T) -> broad(T);
many({k10,_,_}=T) -> broad(T);
many({k11,_,_}=T) -> broad(T);
many({k12,_,_}=T) -> broad(T);
many({k13,_,_}=T) -> broad(T).
broad(T) ->
    [H,_Gone|R]=tuple_to_list(T),
    list_to_tuple([H|R]).
run({a,_}=T) -> slice(T);
run({b,_,_}=T) -> slice(T);
run({c,_,_,_}=T) -> slice(T).
slice(T) ->
    [H,_Gone|R]=tuple_to_list(T),
    list_to_tuple([H|R]).
open(T) ->
    [H,_Gone|R]=tuple_to_list(T),
    list_to_tuple([H|R]).
escape() -> fun indirect/1.
indirect(T) ->
    [H,_Gone|R]=tuple_to_list(T),
    list_to_tuple([H|R]).
