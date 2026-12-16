-module(interval_entry).
-export([verify/1, bounded/1, counter/3, skip/2, pick/2]).
verify(X) when is_integer(X), X >= 4 -> ok;
verify({A,B}) when is_integer(A), A >= 1, is_integer(B), B >= -2 -> ok;
verify(X) -> other(X,no).
other(_,V) -> V.
bounded(X) when is_integer(X), X >= 0 -> valid;
bounded({A,B}) when is_integer(A), A >= 2, is_integer(B), B >= 3 -> valid;
bounded(X) -> other(X,false).
counter([],X,Y) -> {X,Y};
counter([33|Xs],X,_) -> counter(Xs,X+1,2);
counter([_|Xs],X,Y) -> counter(Xs,X,Y+2).
skip([],X) -> X;
skip([33|Xs],X) -> skip(Xs,X+2);
skip([_|Xs],X) -> skip(Xs,X).
pick(X,_Z) ->
    case sample(X) of
        {error,{exists,V}} -> {ok,V};
        Other -> Other
    end.
sample(X) -> get(X).
