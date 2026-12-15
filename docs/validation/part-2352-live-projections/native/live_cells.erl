-module(live_cells).
-export([walk/1,early/1,both/1,pairs/1]).
walk(L) ->
    [begin erlang:display(enter), erlang:display(X) end || X <- L],
    ok.
early(L) ->
    [begin erlang:display(X), erlang:display(done) end || X <- L],
    ok.
both([H|T]) ->
    erlang:display({H,T}),
    erlang:display(H),
    both(T);
both([]) -> ok.
pairs(L) ->
    lists:foreach(fun({K,V}) ->
        erlang:display_string(stdout,"  " ++ atom_to_list(K) ++ ": "),
        erlang:display(V)
    end,L).
