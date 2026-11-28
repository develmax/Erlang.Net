-module(beam_nested_pair_list_probe).
-export([run/1, retained/1, report/2]).
run(Key) ->
    Status = erlang:get(Key),
    ?MODULE:report(before, []),
    case Status of
        ok -> ok;
        {error,{Kind,Detail}} ->
            ?MODULE:report(status, [Kind, Detail]),
            Status
    end.
retained(Key) ->
    Status = erlang:get(Key),
    ?MODULE:report(before, []),
    case Status of
        ok -> ok;
        {error,{Kind,Detail}} ->
            ?MODULE:report(status, [Kind, Detail]),
            {Status, Kind}
    end.
report(Key, Values) -> erlang:put(Key, Values).
