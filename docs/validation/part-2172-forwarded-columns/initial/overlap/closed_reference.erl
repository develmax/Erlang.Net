-module(closed_reference).
-export([build/1,open/1,unknown/1,guarded/1,empty/1,from/1]).
build(A) -> known([{a,A},{b,A}]).
known(L) -> lists:map(fun pair/1,L).
open(L) -> lists:map(fun pair/1,L).
unknown(L) -> untyped(L).
untyped(L) -> lists:map(fun pair/1,L).
guarded(L) when is_list(L) -> proper(L).
proper(L) -> lists:map(fun pair/1,L).
empty(A) -> case A of a -> maybe_empty([]); _ -> maybe_empty([A]) end.
maybe_empty(L) -> lists:map(fun pair/1,L).
from(L) -> cons([ok|L]).
cons(L) -> lists:map(fun pair/1,L).
pair(X) -> {one,X}.
