-module(scheduler_protocol).
-export([set/2,info/1]).

set(Key,Value) -> erlang:system_flag(Key,Value).
info(Key) -> erlang:system_info(Key).
