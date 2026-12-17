-module(rowan_9041).
-export([calc/1,keep/2]).
calc({go, X}) when is_integer(X), X > 13 -> {yes, X + 37};
calc({go, X}) -> {no, X};
calc(_) -> other.
keep(K, List) when is_atom(K) -> lists:filter(fun({Tag,_}) -> Tag =:= K end, List).
