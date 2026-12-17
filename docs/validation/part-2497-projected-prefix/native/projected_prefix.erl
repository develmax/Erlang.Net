-module(projected_prefix).
-export([run/1,open/1]).
-record(row,{key,value}).
run(R=#row{}) -> change(R).
change(R) ->
    X = render(R#row.value),
    R#row{value="prefix: " ++ X}.
open(R) ->
    X = render(R#row.value),
    R#row{value="prefix: " ++ X}.
render(B) when is_binary(B) -> binary_to_list(B);
render(T) -> lists:flatten(io_lib:format("~p",[T])).
