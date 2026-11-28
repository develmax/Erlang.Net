-module(projected_terminal_case).
-export([choose/2,checked/2]).
choose(Input, Carry) ->
    case Input of
        {ready, Value} -> {effect, produce(Value), Input, Carry};
        _ -> {kept, Input, Carry}
    end.
checked(Input, Expected) ->
    case Input of
        {ready, Expected} -> {effect, produce(Expected)};
        _ -> {kept, Input}
    end.
produce(Value) -> erlang:put(projected_terminal_effect, Value), Value.
