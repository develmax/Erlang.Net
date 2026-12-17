-module(singleton_rows).
-export([collect/2, pairs/0]).
pairs() -> [start, {rows,[{x,[a,b]},bad,{y,[c,d]}]}].
collect(Keys=[_,_], Dict) ->
    [A,B]=[orddict:fetch(K, Dict) || K <- Keys],
    {A,[V || {_,V} <- B]};
collect(Key, Rows) ->
    [{Id,Filtered}
     || {Mod,Allowed} <- Rows,
        [_|D] <- [Mod:pairs()],
        {Id,All} <- orddict:fetch(Key,D),
        Pred <- [fun(A) -> lists:keymember(A,1,Allowed) end],
        [_|_] = Filtered <- [lists:filter(Pred,All)]].
