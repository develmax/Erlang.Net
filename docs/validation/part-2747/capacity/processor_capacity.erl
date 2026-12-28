-module(processor_capacity).
-export([run/0]).
run() ->
    {erlang:system_info(logical_processors),
     erlang:system_info(logical_processors_online),
     erlang:system_info(logical_processors_available),
     erlang:system_info(cpu_quota)}.
