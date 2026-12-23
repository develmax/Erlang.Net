-module(demo).
-export([main/1]).
-include("steps.hrl").

main(Args) ->
    Total = loop(20000, 0),
    Add = fun(Inc) ->
        Sum = Inc + Total,
        Sum
    end,
    Value = Add(1),
    try erlang:error(trapped)
    catch error:Why ->
        {Why, Value}
    end,
    case Args of
        [] -> Value;
        _ -> erlang:error(unhandled)
    end.
