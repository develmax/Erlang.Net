-module(tagged_folds).
-export([count/1,names/2,empty/1,present/2,seek/2,fetch/2]).
count([{a,M}]) -> map_size(M);
count([{a,M}|T]) -> map_size(M) + count(T);
count([{b,M,_}|T]) -> map_size(M) + count(T).
names([{a,M}], A) -> maps:keys(M) ++ A;
names([{a,M}|T], A) -> names(T,maps:keys(M) ++ A);
names([{b,M,_}|T], A) -> names(T,maps:keys(M) ++ A).
empty([{a,M}|T]) ->
    S = map_size(M),
    if S =/= 0 -> false; T =:= [] -> true; true -> empty(T) end;
empty([{b,M,_}|T]) ->
    S = map_size(M),
    if S =/= 0 -> false; T =:= [] -> true; true -> empty(T) end.
present(K,[{a,M}|T]) ->
    case maps:is_key(K,M) of
        true -> true; false when T =:= [] -> false; false -> present(K,T)
    end;
present(K,[{b,M,_}|T]) ->
    maps:is_key(K,M) orelse present(K,T).
seek(K,[{a,M}|T]) ->
    case maps:find(K,M) of
        {ok,_}=R -> R; error when T =:= [] -> error; error -> seek(K,T)
    end;
seek(K,[{b,M,A}|T]) ->
    case maps:find(K,M) of
        {ok,F} -> {ok,F(A)}; error -> seek(K,T)
    end.
fetch(K,T) ->
    case seek(K,T) of
        {ok,V} -> V; error -> throw({missing,K})
    end.
