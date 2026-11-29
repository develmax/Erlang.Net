-module(beam_independent_call_frame).
-export([dispatch/1, route/1, note/1]).
dispatch({deliver, Values, Tag}) ->
    lists:foreach(fun(Value) -> ?MODULE:note({Tag, Value}) end, Values),
    erlang:exit(normal);
dispatch(Other) ->
    Other.

route({collect, First, Second, Keep}) ->
    note(start),
    note({First, Second}),
    note(Keep),
    Keep;
route(Other) ->
    Other.

note(Value) ->
    Previous = case erlang:get(observed) of undefined -> []; Seen -> Seen end,
    erlang:put(observed, [Value | Previous]),
    ok.
