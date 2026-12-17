-module(scaled_counts).
-export([one/2, batch/3]).
-compile({inline,[floor_for/1,produce/2]}).
one(F,S) ->
    R = floor_for(S),
    begin_retry(R,F,S).
batch(N,F,S) when is_integer(N) ->
    R = floor_for(S),
    collect(N,[],R,F,S).
floor_for(S) -> erlang:max(width(S)*4,5).
width(S) -> map_size(S).
produce(_Old,R) ->
    case probe() of
        ready -> _ = effect(check,{1,2}), done;
        _ -> done
    end,
    result(R).
probe() -> ready.
effect(check,{1,2}) -> accepted.
result(R) -> R.
begin_retry(R,F,S) -> retry(produce(R,R),R,0,F,S).
retry(X,R,T,F,S) when T < 3 ->
    K = F(X),
    case present(K,S) of
        true -> retry(produce(X,R),R,T+1,F,S);
        false -> K
    end;
retry(X,R,_,F,S) ->
    W = trunc(R*3),
    retry(produce(X,W),W,0,F,S).
present(K,S) -> is_map_key(K,S).
collect(N,A,R,F,S) when N > 0 ->
    K = begin_retry(R,F,S),
    T = save(K,occupied,S),
    collect(N-1,[K|A],R,F,T);
collect(0,A,_,_,_) -> A.
save(K,V,S) -> maps:put(K,V,S).
