-module(join_columns).
-export([run/3,chain/3,choose/5,put/2]).
run(X,{ctx,A,_}=C,D) ->
    B=read(X,D),
    V=merge(A,B,C),
    K=mask(A,B),
    {V,K,B}.
chain(X,{ctx,A,_}=C,D) ->
    T=read(read(A,D),D),
    B=read(X,D),
    V=merge(A,B,C),
    {V,B,choose(V,A,B,D,D:put({code,ok},T))}.
choose([],_,_,D,T) -> D:put({code,empty},T);
choose(_,A,B,D,T) ->
    case mask(A,B) of
        [] -> D:put({code,none},T);
        [_]=L -> D:put({key,one(L)},T)
    end.
read(X,_) -> X.
merge(_,B,_) -> B.
mask([],_) -> [];
mask(long,_) -> [1,2];
mask(A,_) -> [A].
one([A]) -> A.
put(K,T) -> {K,T}.
