-module(captured_filter_probe).
-export([pairs/3,without/2,dead/1,unknown/2]).
pairs(Xs,A,B) ->
    [X || X <- Xs, between(X,A,B)].
between(X,A,B) when X > A, X < B -> true;
between(_,_,_) -> false.
without(Xs,K) ->
    [X || X <- Xs, K /= key(X)].
key({H,_}) -> H.
dead(Xs) ->
    [X || X <- Xs,
          not is_process_alive(X)].
unknown(Xs,A) ->
    [X || X <- Xs, maybe_keep(X,A)].
maybe_keep(a,A) -> A;
maybe_keep(_,_) -> true.
