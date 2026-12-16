-module(length_arms).
-export([run/1]).
run(V) ->
    N = length(V),
    if N < 3 ->
            [small,N|[pack(X) || X <- V]];
       N < 16 ->
            [other,<<5:4,N:4>>|[pack(X) || X <- V]];
       true ->
            begin
                F = fun(X) -> pack(X) end,
                send(F,V,N)
            end
    end.
pack(X) -> {item,X}.
send(F,V,N) -> {N,F(hd(V))}.
