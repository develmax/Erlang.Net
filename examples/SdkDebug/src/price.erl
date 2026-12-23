-module(price).
-export([add/1]).

add({order, Base, [Fee | Rest]}) ->
    Result = Base + Fee,
    case {Result, Rest} of
        {Amount, Items} when Amount > 0 ->
            Summary = {Amount, Items},
            Summary;
        _ ->
            {0, []}
    end.
