-module(callback_lengths).
-export([run/1,open/2]).
run(Pairs) -> longest(Pairs,1).
longest([],N) -> N;
longest([{K,_}|Tail],N) when is_atom(K) ->
    Size=length(atom_to_list(K)),
    if Size > N -> longest(Tail,Size);
       true -> longest(Tail,N)
    end.
open([],N) -> N;
open([{K,_}|Tail],N) when is_atom(K) ->
    Size=length(atom_to_list(K)),
    if Size > N -> open(Tail,Size);
       true -> open(Tail,N)
    end.
