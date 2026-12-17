-module(private_sources).
-export([outer/1,loose/1,bind/1,nested/1,branch/1,open/1]).
outer(L) -> closed([X || X <- L]).
closed(Vs) -> [{tag,V} || V <- Vs].
loose(L) -> open([X || X <- L]).
open(Vs) -> [{tag,V} || V <- Vs].
bind(L) -> X=source(L), {ok,[convert(I) || I <- X]}.
nested(L) -> [H|_] = X=source(L), {H,[convert(I) || I <- X]}.
branch(L) -> {ok,[convert(I) || I <- other(L)]}.
other([]) -> [];
other([_|_]=L) -> source(L);
other(bad) -> [v|bad].
source(L) -> [V || V <- L].
convert(I) -> {item,I}.
