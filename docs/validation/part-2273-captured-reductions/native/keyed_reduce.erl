-module(keyed_reduce).
-export([pick/2,route/3]).
pick(_, []) -> false;
pick(_, [V]) -> V;
pick(K, L) ->
    H = erlang:phash2(K, 4096),
    tl(lists:foldl(fun(V, Acc) ->
        step(H, [erlang:phash2({K,V},4096)|V], Acc)
    end, false, L)).
step(X, [A|_]=L, [B|_]) when A =< X, X < B -> L;
step(X, [A|_], [B|_]=R) when B =< X, X < A -> R;
step(_, L, R) -> max(L,R).
route(K, V, _) ->
    case false /= K andalso fetch(V) of
        [_|_] = Found -> pick(K,Found);
        _ -> node()
    end.
fetch(crash) -> error(unwanted);
fetch(V) -> V.
