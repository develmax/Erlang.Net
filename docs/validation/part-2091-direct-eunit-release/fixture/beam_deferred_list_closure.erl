-module(beam_deferred_list_closure).
-export([select_list/1]).
select_list(Options) ->
    List = [{fixed, Options} | collect(report, Options)],
    Result = consume(List),
    case select(log, Options) of
        absent -> Result;
        Selected ->
            Captured = if is_list(Selected) -> Selected; true -> [default] end,
            [invoke(fun() -> Captured end) | Result]
    end.
collect(Key, Options) -> record(collect), proplists:get_all_values(Key, Options).
consume(List) -> record(consume), List.
select(Key, Options) -> record(select), proplists:get_value(Key, Options, absent).
invoke(Callback) -> record(invoke), Callback().
record(Event) -> put(trace, [Event | get(trace)]).
