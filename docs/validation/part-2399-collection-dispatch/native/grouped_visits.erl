-module(grouped_visits).
-export([visit/1]).
visit(#{inside:=X}) -> visit(X);
visit([X,[]]) -> visit(X);
visit(L=[_|_]) ->
    case lists:all(fun({K,_V}) -> is_atom(K); (_) -> false end,L) of
        true ->
            erlang:put(state,active),
            lists:foreach(fun({K,V}) -> erlang:put(K,V) end,L);
        false ->
            erlang:term_to_binary(L)
    end;
visit(X) -> erlang:term_to_binary(X).
