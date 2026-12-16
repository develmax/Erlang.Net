-module(guarded_quotient).
-export([show/2,indent/1]).
show(Key,N) ->
    if N > 3 -> note(Key), io_lib:format("~w",[N/4]); true -> none end.
note(Key) -> erase(Key).
indent(N) when is_integer(N), N >= 2 -> lists:reverse(lists:duplicate(N*2,x));
indent(_) -> [].
