-module(counted_pairs).
-export([run/2,untyped/2,checked/2]).
run(N,L) when is_integer(N) -> collect(N,L,[]).
collect(0,Rest,Acc) -> {Acc,Rest};
collect(N,Input,Acc) ->
    {Item,Rest}=take(Input),
    collect(N-1,Rest,[Item|Acc]).
take([H|T]) -> {H,T}.
untyped(N,L) -> repeat(N,L,[]).
repeat(0,Rest,Acc) -> {Acc,Rest};
repeat(N,Input,Acc) ->
    {Item,Rest}=take(Input),
    repeat(N-1,Rest,[Item|Acc]).
checked(N,L) when is_integer(N) -> examine(N,L,[]).
examine(0,Rest,Acc) -> {Acc,Rest};
examine(N,Input,Acc) ->
    {Item,Rest}=maybe_take(Input),
    examine(N-1,Rest,[Item|Acc]).
maybe_take([H|T]) -> {H,T};
maybe_take([]) -> empty.
