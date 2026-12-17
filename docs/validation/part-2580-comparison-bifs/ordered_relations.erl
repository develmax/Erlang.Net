-module(ordered_relations).
-export([gt/2,le/2,lt/2,ge/2,small/1,big/1,any/1,trace/0,typed/1]).
gt(X,Y) -> X > Y.
le(X,Y) -> X =< Y.
lt(X,Y) -> X < Y.
ge(X,Y) -> X >= Y.
small(X) when is_integer(X) -> X < 10.
big(X) when is_integer(X) -> X > 99999999999999999999999999999.
any(X) -> X > 10.
typed(X) when is_integer(X) -> 0 < X.
trace() -> put(first,1) > put(second,2).
