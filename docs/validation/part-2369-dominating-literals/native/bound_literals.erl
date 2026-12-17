-module(bound_literals).
-export([route/1, guarded/2, repeat/2, check/2, capture/1, arg/2]).
route(Key) ->
    Prev = put(before,Key),
    Suffix = "tail",
    Payload = lists:reverse([Key,Suffix]),
    case get(before) of
        ok ->
            Next = case Prev of ok -> Suffix ++ "!"; _ -> Suffix end,
            put(after_call,Next),
            {Payload,Next};
        Other -> {error,Other,Suffix}
    end.
guarded(I,V) when is_integer(I) ->
    C = 13,
    X = put(number,I),
    {C-I,V,X};
guarded(_,_) -> bad.
repeat(X,V) ->
    C = 13,
    case X of
        test -> C = V, yes;
        _ -> no
    end.
check(X,V) ->
    C = 13,
    case X of
        C when V =:= C -> same;
        _ -> other
    end.
capture(X) ->
    C = 13,
    case X of true -> fun(C) -> C end; false -> fun(_) -> C end end.
arg(C,X) ->
    C = 13,
    case X of true -> C; false -> false end.
