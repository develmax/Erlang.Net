-module(length_copies).
-export([pad/2,misread/2]).
pad(Key,V) when is_atom(Key) ->
    W = 9,
    S = atom_to_list(Key),
    N = length(S),
    Space = lists:duplicate(W - N, $.),
    put(previous,S ++ Space),
    consume(V);
pad(Other,V) -> {Other,V}.
misread(Key,V) when is_atom(Key) ->
    W = 9,
    S = atom_to_list(Key),
    N = length(S),
    Space = lists:duplicate(W - N, $.),
    put(previous,S ++ Space),
    consume({N,V});
misread(Other,V) -> {Other,V}.
consume(X) -> {got,X}.
