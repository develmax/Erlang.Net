-module(pair_fields).
-export([pick/2, fields/2, counted/1, masked/2, later/1, front/2, plain/2, kept/2, nested/2, choices/2, guarded/2, final_code/2]).
pick(V,T) ->
    {B,N} = case element(1,V) of
        raw -> leaf(element(2,V), []);
        mapped -> case element(2,V) of
            a -> pack([],a,1);
            b -> pack([],b,2);
            E -> exit({bad,{enum,E}})
        end;
        K -> exit({bad,{key,K}})
    end,
    pack(T,B,N).
pack(T,B,N) -> {{T,B},N}.
leaf(X,_) -> {X,1}.
table(S,X,M,T) -> {{S,X,M,T},1}.
fields(V,T) ->
    {_,X,Y,Z} = V,
    {B1,N1} = case X of
        none -> {[],0};
        _ -> case X of
            a -> pack([],a,1);
            b -> pack([],b,2);
            E -> exit({bad,{enum,E}})
        end
    end,
    {B2,N2} = case Y of
        none -> {[],0};
        _ -> table([],Y,[{key,1}],[t])
    end,
    {B3,N3} = leaf(Z,[]),
    Bytes = [B1,B2,B3],
    Len = N1+N2+N3,
    pack(T,Bytes,Len).
counted(Xs) -> fold_codes(Xs,[],0).
fold_codes([],A,N) -> {lists:reverse(A),N};
fold_codes([H|R],A,N) ->
    {B,L} = case H of
        a -> pack([],a,1);
        b -> pack([],b,2);
        E -> exit({bad,{enum,E}})
    end,
    fold_codes(R,[B|A],N+L).
masked(V,T) -> table([],V,[{key,1}],T).
later(A) ->
    _ = table(element(1,A),element(2,A),element(3,A),element(4,A)),
    _ = leaf([last],element(6,A)),
    ok.
pass(X,_) -> X.
width(X,_) -> byte_size(X).
front(V,T) ->
    S = pass(V,T),
    {A,U} = case S of
        [H|R] when is_binary(H) -> {{header,H},R};
        _ -> {none,S}
    end,
    [P|L] = U, B = pass(P,[]),
    case L of [] -> true; _ -> exit({bad,{extra,L}}) end,
    Out = {msg,A,B}, Out.
choices(V,T) ->
    S = pass(V,T),
    case (case S of [H] -> H; _ -> S end) of
        {1,A} -> {one,pass(A,[])};
        {2,A} -> {two,{chunk,pass(A,[])}};
        E -> exit({bad,{key,E}})
    end.
guarded(V,T) ->
    {_,X,Y} = V,
    {A,NA} = case X of
        none -> {[],0};
        _ -> table([],Y,[{key,1}],[])
    end,
    {B,NB} = leaf(Y,[]),
    Bytes = [A,B],
    Len = NA+NB,
    pack(T,Bytes,Len).
plain(V,T) ->
    S = pass(V,T),
    [X|R] = S, A = begin N = width(X,[]), if 0 =< N, N =< 3 -> N; true -> exit({bad,{range,large}}) end end,
    [P|U] = R, B = {box,P},
    [Q|L] = U, C = {payload,Q},
    case L of [] -> true; _ -> true end,
    Out = {row,A,B,C}, Out.
kept(V,T) ->
    S = pass(V,T),
    [X|R] = S, A = begin N = width(X,[]), if 0 =< N, N =< 3 -> N; true -> exit({bad,{range,large}}) end end,
    [P|U] = R, B = pass(P,[]),
    [Q|L] = U, C = {payload,Q},
    case L of [] -> true; _ -> true end,
    Out = {row,A,B,C}, Out.
nested(V,T) ->
    S = pass(V,T),
    [X|R] = S, A = begin N = width(X,[]), if 0 =< N, N =< 3 -> N; true -> exit({bad,{range,large}}) end end,
    [P|L] = R, B = {box,pass(P,[])},
    case L of [] -> true; _ -> true end,
    Out = {row,A,B}, Out.
final_code(V,T) ->
    {_,X,Y,Z} = V,
    {B1,N1} = leaf(X,[]),
    {B2,N2} = leaf(Y,[]),
    {B3,N3} = case Z of
        a -> pack([],a,1);
        b -> pack([],b,2);
        E -> exit({bad,{enum,E}})
    end,
    Bytes = [B1,B2,B3],
    Len = N1+N2+N3,
    pack(T,Bytes,Len).