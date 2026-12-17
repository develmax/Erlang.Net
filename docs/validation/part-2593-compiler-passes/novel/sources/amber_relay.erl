-module(amber_relay).
-export([probe/0, accept/1]).
accept(A) -> classify(atom_to_list(A)).
classify([H|_]) -> H /= 215 andalso 90 < H;
classify([]) -> false.
probe() ->
    true = accept(z),
    false = accept('Z'),
    false = accept('\x{D7}'),
    false = accept(''),
    ok.
