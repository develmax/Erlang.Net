-module(ordered_inputs).
-export([send/3,open/4,choice/2,twice/2,read/2,items/0,first/1,second/1]).
send(A,B,C) -> closed(A,B,green,C).
closed(A,B,K,C) ->
    Name = identity(A,B,K),
    Message = {push,A,B,K,C},
    reply(Name,Message).
open(A,B,K,C) ->
    Name = identity(A,B,K),
    Message = {push,A,B,K,C},
    reply(Name,Message).
identity(A,B,K) -> {K,A,B}.
reply(Name,Message) -> {Name,Message}.
choice(A,B) when is_atom(B) -> reply(first(A),second(B));
choice(A,B) when is_list(B) -> reply(first(A),B).
twice(A,B) when is_list(B) -> reply(first(A),second(B));
twice(A,B) when is_atom(B) -> reply(first(A),B).
first(A) -> self() ! {first,A}.
second(B) -> self() ! {second,B}.
items() -> get(items).
read(M,Acc) ->
    case M:items() of
        [] -> [M|Acc];
        More -> reply(More,[M|Acc])
    end.
