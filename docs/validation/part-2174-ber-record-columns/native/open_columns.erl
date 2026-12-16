-module(open_columns).
-export([chunk/2]).
chunk(Options,B) -> chunk_read(Options,B).
chunk_header(<<0:1,F:1,K:6,N:8,V:N/binary,T/binary>>) -> {F,K,V,T};
chunk_header(<<1:1,K:7,V/binary>>) -> {2,K,V,<<>>}.
chunk_plain(B) ->
    {F,K,V,T} = chunk_header(B),
    case F of
        1 -> {{K,chunk_parts(V)},T};
        0 -> {{K,V},T};
        2 -> {L,R} = chunk_more(V,[]), {{K,L},R}
    end.
chunk_parts(V) -> [V].
chunk_more(<<0,0,T/binary>>,A) -> {lists:reverse(A),T};
chunk_more(B,A) -> {H,T} = chunk_plain(B), chunk_more(T,[H|A]).
chunk_read([{one,K}],B) ->
    case chunk_header(B) of {F,K,V,T} -> chunk_form(F,K,V,[],T); _ -> missing end;
chunk_read([{one,K,D}],B) ->
    case chunk_header(B) of {F,K,V,T} -> chunk_form(F,K,V,D,T); _ -> missing end;
chunk_read([{two,K,D}],B) ->
    case chunk_header(B) of {F,K,V,T} -> chunk_form(F,K,V,D,T); _ -> missing end;
chunk_read([{choose,K}],B) ->
    case chunk_header(B) of {_F,K,V,T} -> {{K,V},T}; _ -> missing end;
chunk_read([{choose,K}|R],B) ->
    case chunk_header(B) of {_F,K,V,T} -> {{K,chunk_parts(V)},T}; _ -> chunk_read(R,B) end;
chunk_read([{req,D}],B) -> {F,K,V,T} = chunk_header(B), chunk_form(F,K,V,D,T);
chunk_read([req|R],B) -> {F,K,V,T} = chunk_header(B), chunk_form(F,K,V,R,T);
chunk_read([],B) -> chunk_plain(B).
chunk_form(_F=2,K,V,D,_) -> {L,T} = chunk_indef(D,V,[]), {{K,L},T};
chunk_form(1,K,V,[D],T) when is_list(D) -> {{K,chunk_items(D,V)},T};
chunk_form(1,K,V,D,T) -> {{K,chunk_items(D,V)},T};
chunk_form(0,K,V,_D,T) -> {{K,V},T}.
chunk_indef(_D,<<0,0,T/binary>>,A) -> {lists:reverse(A),T};
chunk_indef([H|D],B,A) ->
    case chunk_read([H],B) of
        {V,T} -> chunk_indef(D,T,[V|A]);
        missing -> chunk_indef(D,B,A)
    end.
chunk_items([D=[L]],B) when is_list(L) -> chunk_items(D,B);
chunk_items(_D,<<>>) -> [];
chunk_items([req|R],B) -> {H,T} = chunk_plain(B), [H|chunk_items(R,T)];
chunk_items([{A,_}|_]=D,B) when A =:= raw; A =:= sub; A =:= parts ->
    {_F,K,V,T} = chunk_header(B),
    case chunk_find(K,D) of
        {raw,_} -> N = byte_size(B) - byte_size(T), <<X:N/binary,T/binary>> = B, X;
        {sub,R} -> {X,T} = chunk_read(R,V), {K,X};
        {parts,_} -> [{K,chunk_parts(V)}];
        absent -> {X,_} = chunk_plain(B), X
    end;
chunk_items([H|R],B) ->
    case chunk_read([H],B) of
        {X,T} -> [X|chunk_items(R,T)];
        missing -> chunk_items(R,B)
    end;
chunk_items([],B) -> {X,T} = chunk_plain(B), [X|chunk_items([],T)].
chunk_find(K,[{A,K}|R]) -> {A,R};
chunk_find(K,[D]) when is_list(D) -> chunk_find(K,D);
chunk_find(K,[_H|R]) -> chunk_find(K,R);
chunk_find(_,[]) -> absent.