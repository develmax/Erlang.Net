-module(prefix_result).
-export([run/1,keep/1]).
run(L) -> lists:map(fun(X) -> "ab_" ++ Tail = filename:rootname(X), Tail end,L).
keep(X) -> [a,Tag|Rest] = erlang:hd(X), {Tag,Rest}.
