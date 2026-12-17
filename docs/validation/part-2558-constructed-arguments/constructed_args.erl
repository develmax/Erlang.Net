-module(constructed_args).
-export([stack/2,constant/1,alias/2,reverse/2]).
stack(A,B) -> case check(B) of true -> send(A,{key,B},tag); false -> error end.
constant(B) -> case check(B) of true -> send(first,{key,B},tag); false -> error end.
alias(A,B) -> case check(B) of true -> send(A,{key,B},A); false -> error end.
reverse(A,B) -> case check(B) of true -> send(first,{key,B},A); false -> error end.
check(B) -> is_integer(B).
send(A,B,C) -> {A,B,C}.
