-module(protected_pairs).
-export([route/1]).
route({convert,Input}) ->
    try erlang:binary_to_term(Input) of
        V -> erlang:put(result,V), erlang:put(done,true)
    catch _:_ -> erlang:term_to_binary(Input)
    end;
route({raw,V}) when is_map(V) -> wrap(maps:to_list(V));
route({raw,V}) -> wrap(V);
route({First,Second}) when is_list(First), is_list(Second) ->
    erlang:put(header, First ++ "!"),
    [begin erlang:put(step,true), erlang:put(last,X) end || X <- Second],
    finished.
wrap(X) -> {wrapped,X}.
