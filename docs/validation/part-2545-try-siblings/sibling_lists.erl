-module(sibling_lists).
-export([read/2,nested/2,inside/1]).
read(Names, Values) ->
    Keys=[{K,true} || K <- Names],
    Reversed=[lists:reverse(V) || V <- Values],
    try lists:zip(Keys, Reversed) catch error:function_clause -> length_mismatch end.
nested(Rows,Key) ->
    case Rows of
        {values,Xs} ->
            Vs=[V || #{Key:=V} <- Xs],
            Total=lists:foldl(fun(V,Acc) -> V+Acc end,0,Vs),
            N=try length(hd(Xs)) catch _:_ -> 0 end,
            {Total,N,[{X,Total} || X <- Vs]};
        _ -> none
    end.
inside(Xs) ->
    try [lists:reverse(X) || X <- Xs] catch error:_ -> bad end.
