-module(measured_pairs).
-export([wrap/2,fold/4,mixed/4,unsafe/2,unproven/3]).
wrap(Type,Data) -> header(Type,{1,9},Data).
header(Type,{A,B},Data) ->
    Len = iolist_size(Data),
    [<<Type,A,B,Len:16>>,Data].
fold(T,[H|R],S,A) ->
    {Out,Next} = step(T,H,S),
    fold(T,R,Next,[Out|A]);
fold(_,[],S,A) ->
    {lists:reverse(A),S}.
step(T,H,S) -> {{T,H},S+1}.
mixed(T,[H|R],S,A) ->
    {Out,Next} = maybe_step(T,H,S),
    mixed(T,R,Next,[Out|A]);
mixed(_,[],S,A) ->
    {lists:reverse(A),S}.
maybe_step(ok,H,S) -> {H,S};
maybe_step(_,_,_) -> invalid.
unsafe(T,D) -> unproven(T,{1,9},D).
unproven(T,{A,B},D) ->
    Len = iolist_size(D),
    [<<T,A,B,Len:16>>,D].
