-module(layer_ops).
-export([push/3, maybe_cut/2, cut/2, uncertain/2, probe/2]).
-compile(inline).
push(K,V,[{slot,M}]) -> [{slot,maps:put(K,V,M)}];
push(K,V,[{slot,M}|R]) -> [{slot,maps:put(K,V,M)}|maybe_cut(K,R)];
push(K,V,R) -> [{slot,maps:put(K,V,#{})}|maybe_cut(K,R)].
maybe_cut(K,R) ->
    case has(K,R) of true -> cut(K,R); false -> R end.
has(K,[{slot,M}|R]) -> maps:is_key(K,M) orelse has(K,R);
has(K,[{more,M,_}|R]) -> maps:is_key(K,M) orelse has(K,R);
has(_,[]) -> false.
uncertain(K,R) ->
    case probe(K,R) of true -> cut(K,R); false -> R end.
probe(K,R) -> K orelse R.
cut(K,[{slot,M}=A|R]) ->
    case maps:take(K,M) of
        {_,N} -> [{slot,N}|R];
        error -> cut_next(K,R,A)
    end;
cut(K,[{more,M,X}=A|R]) ->
    case maps:take(K,M) of
        {_,N} when map_size(N) =:= 0 -> R;
        {_,N} -> [{more,N,X}|R];
        error -> [A|cut(K,R)]
    end.
cut_next(K,[{more,M,X}=A|R],Prev) ->
    case maps:take(K,M) of
        {_,N} when map_size(N) =:= 0 -> combine(Prev,R);
        {_,N} -> [Prev,{more,N,X}|R];
        error -> [Prev,A|cut(K,R)]
    end.
combine({slot,P},[{slot,Q}|R]) -> [maps:merge(Q,P)|R];
combine(P,R) -> [P|R].
