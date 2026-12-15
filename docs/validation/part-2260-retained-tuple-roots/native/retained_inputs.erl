-module(retained_inputs).
-export([build/2]).
build(Key, Value) ->
    _ = ensure(Key),
    finish({result,Key,Value}).
ensure(Key) -> erlang:put(key,Key).
finish(X) -> X.
