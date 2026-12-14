-module(beam_transitive_record_checks).
-export([identity/1]).
-record(entry,{value}).

identity(Value) -> Value.
inspect(Record, keep) -> Record;
inspect(#entry{value=Value}, read) -> Value.
