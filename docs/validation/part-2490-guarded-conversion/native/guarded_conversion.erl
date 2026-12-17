-module(guarded_conversion).
-export([run/1,keep/1]).
run(V) when is_integer(V) -> integer_to_list(V);
run([]) -> [];
run(V) when is_list(V) ->
    try unicode:characters_to_list(V)
    catch _:_ -> io_lib:format("~p",[V]) end;
run(V) -> io_lib:format("~p",[V]).
keep(V) when is_list(V) ->
    try unicode:characters_to_list(V)
    catch _:_ -> io_lib:format("~p",[V]) end;
keep(V) -> io_lib:format("~p",[V]).
