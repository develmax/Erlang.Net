-module(projected_filter).
-export([members/2]).
fields({A,B,C}) -> {A,B,C}.
members(Source, Key) ->
    {A,B,C} = fields(Source),
    case invoke(fun() -> read({Key,A,B,C}) end) of
        {failed, Why} -> {error, Why};
        {ready, Rows} ->
            {ok, [V || {item,{K,X,Y,Z},V} <- Rows,
                       K == Key, X == A, Y == B, Z == C]}
    end.
invoke(F) -> F().
read(Key) -> {ready,[{item,Key,yes},{item,{other,a,b,c},no},bad]}.
