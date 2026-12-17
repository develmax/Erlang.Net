-module(tarn_sill).
-export([probe/0, read/1]).
read(A) when is_atom(A) -> run(atom_to_list(A));
read({float,F}) when is_float(F) -> run([F]).
run([H|_]) -> H /= 215 andalso 90 < H;
run([]) -> false.
probe() ->
    true = read(z),
    false = read({float,215.0}),
    true = read({float,90.5}),
    ok.
