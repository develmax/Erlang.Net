-module(branch_consumer).
-export([run/5,flip/5,repeated/5]).
run(A,B,C,D,X) ->
    Val = case lists:last(X) of
        true -> four(D,C,A,B);
        false -> two(A,B)
    end,
    lists:reverse(Val).
flip(A,B,C,D,X) ->
    Value = case lists:last(X) of
        first -> two(D,C);
        second -> four(B,A,D,C)
    end,
    lists:reverse(Value).
repeated(A,B,C,D,X) ->
    A = case lists:last(X) of
        true -> four(D,C,A,B);
        false -> two(A,B)
    end,
    lists:reverse(A).
four(A,B,C,D) -> [A,B,C,D].
two(A,B) -> [A,B].
