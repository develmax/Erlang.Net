-module(throw_scope).
-export([pick/1,same/1]).
pick(X) ->
    case X of
        {early,Reason} -> Reason;
        {later,Value} ->
            try fail(Value)
            catch throw:{bad,Reason} -> {error,Reason} end
    end.
fail(Value) -> throw({bad,Value}).
same(X) ->
    case X of
        {early,Reason} -> Reason;
        {later,Reason} ->
            try bound(Reason)
            catch throw:{bad,Reason} -> {error,Reason} end
    end.
bound(Value) -> throw({bad,{wrapped,Value}}).
