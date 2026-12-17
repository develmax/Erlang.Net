-module(retire_probe).
-export([fold/1,fill/2,signal/1,keep/2]).
fold(X) ->
    F=fun(V,A) -> [V|A] end,
    Values=source(X),
    final(lists:foldl(F, [], Values)).
source(X) -> X.
final(X) -> {result,X}.
fill(Cs,L) ->
    Z=lists:duplicate(lists:sum(Cs) div 4,0),
    lists:reverse(Z ++ L).
signal(To) ->
    source(start),
    To ! {self(),hello},
    final(done).
keep(X,L) ->
    Z=source(X),
    H=lists:append(Z,L),
    finish(H,L).
finish(H,L) -> {H,L}.
