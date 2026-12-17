-module(divided_ranges).
-export([run/1, direct/1, unknown/1, capture/0]).
run(I) ->
    X = (I bsr 6) band 63,
    Y = I band 63,
    [emit(X div 8),emit(X rem 8),emit(Y div 8),emit(Y rem 8)].
emit(V) when V < 4 -> 40 + V;
emit(V) -> 90 + (V - 4).
direct(I) -> [alternate((I band 31) div 4),alternate((I band 15) rem 5)].
alternate(V) when V < 3 -> 10 + V;
alternate(V) -> 32 + (V - 3).
unknown(V) when V < 4 -> 40 + V;
unknown(V) -> 90 + (V - 4).
capture() -> fun escape/1.
escape(V) when V < 4 -> 40 + V;
escape(V) -> 90 + (V - 4).
