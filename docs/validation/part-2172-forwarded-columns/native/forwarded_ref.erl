-module(forwarded_ref).
-export([walk/1, other/1, wrap/1, unsafe/1, open/1, direct/1, render/1]).
walk(List) -> lists:map(fun pair/1, List).
render(List) -> lists:map(fun text/1, List).
text(X) -> io_lib:format("~p",[X]).
pair(X) -> {value,X}.
other(List) -> lists:map(fun erlang:is_integer/1,List).
wrap(List) when is_list(List) ->
    F=fun(X) -> classify(List,X) end,
    F.
classify([],X) -> {empty,X};
classify(Else,X) -> {Else,X}.
unsafe(List) when is_list(List) ->
    F=fun(List) -> choose(List) end,
    F.
open(List) when is_list(List) ->
    F=fun() -> choose(List) end,
    F.
direct(X) -> choose(X).
choose([]) -> empty;
choose(X) -> {other,X}.
