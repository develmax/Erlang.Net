-module(key_cases).
-export([pairs/2, right/2, names/2, dependent/2, prior/2, mixed/2]).

pairs(L, R) ->
    [{A, B} || {X, A} <- L, {Y, B} <- R, X =:= Y, B >= 0].

right(L, R) ->
    lists:foldr(fun(V, A) -> A * 10 + V end, 0,
                [B || X <- L, {Y, B} <- R, Y =:= X]).

names(Keys, Orders) ->
    [Q || K <- Keys, #{region := R, paid := true, quantity := Q} <- Orders, K =:= R].

%% These require scans. The inner name shadows a parameter, an earlier
%% predicate can fail, and numeric promotion can change the comparison type.
dependent(Groups, Rates) -> [X || {K, Rates} <- Groups, X <- Rates, X =:= K].
prior(L, R) -> [X || X <- L, Y <- R, 1 div Y > 0, X =:= Y].
mixed(L, R) -> [X || X <- L, Y <- R, X =:= Y].
