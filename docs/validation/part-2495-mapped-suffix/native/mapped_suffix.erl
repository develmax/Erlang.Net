-module(mapped_suffix).
-export([run/2,live/3]).
run(C,Rows) -> [[visit(C,R),done,42] || R <- Rows].
live(C,Rows,T) -> [[visit(C,R),T] || R <- Rows].
visit(C,R) ->
    put(last,R),
    {C,R}.
