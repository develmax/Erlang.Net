-module(mapped_call).
-export([run/2,closed/2,reverse/2]).
run(Vs,F) -> [F(X) || X <- Vs].
closed(Vs,Tag) ->
    F = fun(X) -> {Tag,X} end,
    [F(X) || X <- Vs].
reverse(Funs,A) -> [F(A) || F <- Funs].
