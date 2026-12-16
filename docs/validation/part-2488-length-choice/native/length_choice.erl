-module(length_choice).
-export([run/1,append/1,other/1]).
run(V) ->
    L = value(V),
    if length(L) > 3 ->
            lists:sublist(L,1,3) ++ [more];
       true -> L
    end.
append(V) ->
    L = value(V) ++ [tail],
    if length(L) > 3 ->
            lists:sublist(L,1,3) ++ [more];
       true -> L
    end.
other(V) ->
    L = value(V),
    if length(L) > 4 -> [long]; true -> [short] end.
value(V) -> get(V).
