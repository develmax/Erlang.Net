-module(statistics_protocol).
-export([sample/1,flag/2,bump/1,collect/0,query/0]).

sample(Key) -> {ok,erlang:statistics(Key)}.
flag(Flag,Value) -> erlang:system_flag(Flag,Value).
bump(N) -> erlang:bump_reductions(N).
collect() -> erlang:garbage_collect().
query() -> erlang:process_info(self(),[status,message_queue_len,messages]).
