-module(topology_protocol).
-export([system_flag/2,system_info/1,set_cpu_topology/1]).

system_flag(Key,Value) -> erlang:system_flag(Key,Value).
system_info(Query) -> erlang:system_info(Query).
set_cpu_topology(Value) -> erlang:set_cpu_topology(Value).
