-define(NEXT(X), (X) - 1).
-ifdef(DISABLED).
unused() -> unreachable.
-endif.

loop(0, Acc) ->
    Acc;
loop(N, Acc) ->
    Next = ?NEXT(N),
    loop(Next, Acc + 1).
