-module(rebuilt_pairs).
-export([run/2,swapped/2,checked/2,bound/2]).
run([], A) -> {done,A};
run([H|T], A) ->
    {K,V} = split(H,[]),
    run(T,[{K,V}|A]).
swapped([], A) -> A;
swapped([H|T], A) ->
    {K,V}=split(H,[]),
    swapped(T,[{V,K}|A]).
checked([], A) -> A;
checked([H|T], A) ->
    {K,V}=unknown(H),
    checked(T,[{K,V}|A]).
bound(K,H) ->
    {K,V}=split(H,[]),
    [{K,V}].
split(H,A) -> {H,A}.
unknown(X) -> X.
