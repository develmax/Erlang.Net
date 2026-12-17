-module(length_path).
-export([run/1,maybe/2,wrapped/1]).
run(V) ->
    N = length(V),
    if N < 3 -> [small,N|[pack(X) || X <- V]];
       true -> [large,N|[pack(X) || X <- V]]
    end.
maybe(Flag,V) ->
    if Flag -> [length(V)];
       true -> [other|[pack(X) || X <- V]]
    end.
wrapped(V) ->
    N = length(V),
    send(N, [pack(X) || X <- V]).
pack(X) -> {item,X}.
send(N,L) -> {N,L}.
