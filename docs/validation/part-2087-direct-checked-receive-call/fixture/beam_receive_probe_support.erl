-module(beam_receive_probe_support).
-export([select/1,dispatch/4]).
select(Value) -> Value.
dispatch(First, Pid, Second, Third) when is_pid(Pid) -> {First,Second,Third}.
