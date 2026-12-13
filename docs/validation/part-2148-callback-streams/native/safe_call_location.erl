-module(safe_call_location).
-export([forward/1, keep/1, accept/1, throwing/1]).
forward(Observer) ->
    Ref = erlang:make_ref(),
    Args = [{ref, Ref}, Observer],
    Spec = #{ref => Ref, args => Args},
    ?MODULE:accept(Spec).
keep(Value) ->
    Ref = erlang:make_ref(), Result = ?MODULE:throwing(Value),
    {Ref, Result}.
accept(Spec) -> Spec.
throwing(Value) -> erlang:element(2, Value).