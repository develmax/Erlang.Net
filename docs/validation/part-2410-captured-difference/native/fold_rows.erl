-module(fold_rows).
-export([collect/2,pairs/0]).
pairs() -> [start,{rows,[{x,[a,b]},bad,{y,[c,d]}]}].
collect(Keys=[_,_], Dict) ->
    [A,B]=[orddict:fetch(K,Dict) || K <- Keys],
    C=lists:append([A|[V || {_,V} <- B]]),
    lists:foldl(fun({K,V},D)->orddict:store(K,V,D) end,Dict,lists:zip([reset|Keys],[[],C,[]]));
collect(special=Key,Dict) ->
    Zed=orddict:find(base,Dict),
    Entries=entries(Dict),
    Values=orddict:fetch(Key,Dict),
    Avoid=lists:append([As || {_,As} <- Values]),
    orddict:store(Key,maps:fold(fun(M,As,A)->add(M,As -- Avoid,Zed,A) end,Values,Entries),Dict);
collect(Key,Dict) ->
    Rows=orddict:fetch(input,Dict),
    FilteredRows=[{Id,Filtered}
     || {Mod,Allowed} <- Rows,
        [_|D] <- [Mod:pairs()],
        {Id,All} <- orddict:fetch(Key,D),
        Pred <- [fun(A) -> lists:keymember(A,1,Allowed) end],
        [_|_] = Filtered <- [lists:filter(Pred,All)]],
    orddict:store(Key,lists:foldl(fun put_row/2,orddict:fetch(Key,Dict),FilteredRows),Dict).
add(K,L,Z,A) -> [{K,L,Z}|A].
entries(D) -> orddict:fetch(entries,D).
put_row(X,A) -> [X|A].
