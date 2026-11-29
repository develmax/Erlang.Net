-module(beam_single_deferred_field).
-export([retained/1,recursive/1,erlang_only/1]).
retained({tag, Field} = Carrier) ->
    note(before_call),
    note(Field),
    Carrier;
retained(Other) ->
    Other.
recursive({tag, Field}) ->
    note(before_call),
    note(Field),
    done;
recursive(Other) ->
    Other.
erlang_only({tag, Field}) ->
    erlang:put(phase, before_call),
    {after_call, Field};
erlang_only(Other) ->
    Other.
note(Value) ->
    erlang:put(phase, Value).
