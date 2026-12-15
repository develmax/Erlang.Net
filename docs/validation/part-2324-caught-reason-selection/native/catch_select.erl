-module(catch_select).
-export([wrap/3,retained/2]).
wrap(A,B,C) ->
    case catch risky(A,B,C) of
        {'EXIT',missing} -> exit({args,A,B,C});
        {'EXIT',Reason} -> exit(Reason);
        Value -> finish(Value)
    end.
retained(A,B) ->
    case catch other(A,B) of
        {'EXIT',missing} -> exit({args,A,B});
        {'EXIT',Reason} -> exit(Reason);
        Value -> {Value,A}
    end.
risky(fail,B,_) -> exit(B);
risky(A,B,C) -> {A,B,C}.
other(fail,B) -> exit(B);
other(A,B) -> {A,B}.
finish(X) -> {ok,X}.
