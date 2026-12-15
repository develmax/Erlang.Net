-module(counted_transfer).
-export([pop/5,perform/1]).
pop({Count,Q},Key,_Reason,Name,Table) ->
    {{value,Item},Rest}=queue:out(Q),
    dispatch(Count-2,Key,Item,Rest,Name,Table).
dispatch(N,K,{K,_},Q,Name,T) ->
    commit(N,Q,Name,T);
dispatch(N,K,Item,Q,Name,T) ->
    write(Name,{N,remove(K,queue:from_list([Item]),Q)},T).
commit(0,Q,Name,T) ->
    true=queue:is_empty(Q),
    drop(Name,T);
commit(N,Q,Name,T) ->
    start(queue:head(Q)),
    write(Name,{N,Q},T).
write(K,V,T) -> maps:put(K,V,T).
drop(K,T) -> maps:remove(K,T).
start(X) -> put(started,X).
remove(K,Front,Q) -> queue:join(Front,queue:from_list([V || {Id,_}=V <- queue:to_list(Q),Id=/=K])).
perform({M,F,A}) -> apply(M,F,A);
perform([Fun|Args]) -> apply(Fun,Args);
perform({Fun,A}) -> Fun(A);
perform(Fun) -> Fun().
