#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    {module,live_roots}=code:load_abs("artifacts/roots-2735/live_roots"),
    [io:format("~w ~w~n",[Q,live_roots:run(N,Q)]) || Q <- [on_heap,off_heap], N <- [17,9001]].
