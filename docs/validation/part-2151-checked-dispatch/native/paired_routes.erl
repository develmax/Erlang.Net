-module(paired_routes).
-export([pick/3, retry/3, invoke/3, split/3, run/1, merge/3]).
pick([{flag,_}|T], a, V) when is_list(V) -> merge(T,V);
pick(T,a,V) when is_list(V) -> merge(T,V);
pick([{opt,on}|T], b, V) -> merge(T,V);
pick(T,b,V) -> merge(T,V);
pick(_,K,_) -> {error,{missing,K}}.
retry([{flag,_}|T],a,V) when is_list(V) -> merge(T,V);
retry(T,a,V) -> merge(T,V);
retry(_,K,_) -> {error,{missing,K}}.
merge(A,B) -> {A,B}.
invoke(M,A,B) ->
    case catch M:run(A) of
        {ok,V} -> {ok,V};
        {error,V} -> merge(V,A,B);
        {'EXIT',Other} -> merge(Other,A,B)
    end.
split(M,A,B) ->
    case catch M:run(A) of
        {ok,V} -> {ok,V};
        {error,V} -> merge(V,A,B);
        {'EXIT',Other} -> merge(Other,B,A)
    end.
merge(A,B,C) -> {A,B,C}.
run(Value) -> Value.
