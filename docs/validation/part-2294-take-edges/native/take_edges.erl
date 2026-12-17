-module(take_edges).
-export([drop/3,bind/5,unwrap/1,pop/2]).
-record(box,{items,marker}).
pop(K,M) -> drop(K,M,[]).
drop([K|T],M,A) ->
    case maps:take(K,M) of
        {none,N} -> drop(T,N,A);
        {V,N} -> drop(T,N,[{K,V}|A])
    end;
drop([],M,A) -> {M,A}.
bind(A,B,C,D,M) ->
    case pick(A,B) of
        {yes,K} ->
            case maps:take(K,M) of
                {V,N} ->
                    R=proplists:get_value(C,V),
                    {maps:put(C,R,D),N};
                error -> {D,M}
            end;
        no -> {D,M}
    end.
pick(true,B) -> {yes,B};
pick(_,_) -> no.
unwrap(#box{marker=empty}=S) -> S;
unwrap(#box{marker={save,V}}=S) -> S#box{marker=V};
unwrap(#box{marker={give,V}}) -> V.
