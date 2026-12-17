-module(beam_transitive_record_checks).
-export([checked/1]).
-record(entry,{value}).

checked(Record = #entry{}) -> inspect(Record, again).
inspect(Record = #entry{value=Value}, Mode) ->
    case Mode of
        stop -> Value;
        again -> relay(Record)
    end.
relay(Record) -> inspect({other, Record}, stop).
