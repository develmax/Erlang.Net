-module(flag_protocol).
-export([system_flag/2,system_info/1,statistics/1]).

system_flag(Key,Value) -> erlang:system_flag(Key,Value).
system_info(Key) -> erlang:system_info(Key).
statistics(Key) -> erlang:statistics(Key).
