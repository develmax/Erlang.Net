-module(prices).
-export([triple/2, single/2, composite/2, separate/2, conjunction/2, reverse/2, residual/2]).

single(L, R) ->
    [{Id, P} || {A, _, Id} <- L, {X, _, P} <- R, X =:= A].

composite(L, R) ->
    [{Id, P} || {A, B, Id} <- L, {X, Y, P} <- R, {A, B} =:= {X, Y}].

separate(L, R) ->
    [{Id, P} || {A, B, Id} <- L, {X, Y, P} <- R, X =:= A, B =:= Y].

conjunction(L, R) ->
    [{Id, P} || {A, B, Id} <- L, {X, Y, P} <- R, A =:= X andalso Y =:= B].

reverse(L, R) ->
    lists:foldr(fun(V, Acc) -> Acc * 10 + V end, 0,
        [P || {A, B, _} <- L, {X, Y, P} <- R, {X, Y} =:= {A, B}]).

residual(L, R) ->
    [{Id, P} || {A, B, Id} <- L, {X, Y, P} <- R, A =:= X, B =:= Y andalso P > 0].

triple(L, R) ->
    [Id || {A, B, Id} <- L, {X, Y, P} <- R, {A, B, Id} =:= {X, Y, P}].
