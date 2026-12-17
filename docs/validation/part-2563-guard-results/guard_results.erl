-module(guard_results).
-export([nonneg/1,dec/1,edge/1,below/1,eq/2,alt/2,flag/1,other/1,unsafe/1]).
nonneg(X) when is_integer(X), X>=0 -> true;
nonneg(_) -> false.
dec(X) when X>=$0, X=<$9 -> true;
dec(_) -> false.
edge(X) -> is_integer(X) andalso X>=1.
below(X) when is_integer(X), X<4 -> true;
below(_) -> false.
eq(X,Y) when X==Y -> true;
eq(_,_) -> false.
alt(X,Y) when X>Y -> true;
alt(_,_) -> false.
flag({key,X}) when is_integer(X) -> true;
flag(_) -> false.
other(X) when X>=0 -> ok;
other(_) -> false.
unsafe(X) when element(1,X) -> true;
unsafe(_) -> false.
