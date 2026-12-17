-module(cobalt_delta).
-export([probe/0, accept/1, classify/1]).
accept(A) -> classify(atom_to_list(A)).
classify([H|_]) -> H /= 215 andalso 90 < H;
classify([]) -> false.
probe() ->
    true = accept(z),
    false = classify([215.0]),
    true = classify([90.5]),
    false = classify([]),
    ok.
