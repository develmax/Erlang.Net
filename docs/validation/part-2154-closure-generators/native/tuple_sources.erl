-module(tuple_sources).
-export([group/1, unknown/1, prefix/1]).
group(Input) ->
    Pairs = [{X,N} || {X,N} <- Input, is_list(X), is_integer(N), N > 0],
    First = [Xs || {Xs,_} <- Pairs],
    Flat = [{X,N} || {Xs,N} <- Pairs, X <- Xs],
    {First,Flat}.
unknown(Input) ->
    Mixed = [X || X <- Input, is_tuple(X)],
    [Y || {_,Y} <- Mixed].
prefix("a") -> e;
prefix("ab") -> b;
prefix("ac") -> c;
prefix(_) -> no.
