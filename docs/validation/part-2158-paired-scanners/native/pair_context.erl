-module(pair_context).
-export([run/1,collect/2,receive_one/1]).
run(P) ->
    case catch lookup(P) of
        {bad,Detail} -> {error,Detail,get(error_key)};
        Output -> {ok,Output,get(ok_key)}
    end.
lookup(P) -> get(P).
collect(stop,Acc) -> lists:reverse(Acc);
collect(P,Acc) ->
    case catch lookup(P) of
        {bad,Info} -> {bad,Info};
        {Item,Rest} when is_tuple(Item) -> collect(Rest,[Item|Acc])
    end.
receive_one(stop) -> {{last,get(ok_key)},stop};
receive_one(P) when is_list(P) ->
    case catch lookup(P) of
        {bad,Info} -> {{failed,Info,get(error_key)},none};
        {Token,Rest} when is_tuple(Token) -> {{ok,[Token],get(ok_key)},Rest}
    end.
