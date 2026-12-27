-module(trace_projection).
-export([run/2]).

run(Input, Token) ->
    try fail(Input) of
        Value -> {ok, Value, Token}
    catch
        throw:{error, Reason} ->
            {handled, Reason, Token};
        Class:Reason:Trace ->
            {caught, Class, Reason, Trace, Token}
    end.

fail({fail, Reason}) -> erlang:error(Reason);
fail({exit, Reason}) -> exit(Reason);
fail({throw, Reason}) -> throw(Reason);
fail(Value) -> Value.
