-module(list_reductions).
-export([reduce/1, pair/1, unchecked/1, pages/2, scan/3]).
-record(columns,{x,y,z}).
reduce(Rows) ->
    {Xs,Zs,Ys} = columns(Rows),
    #columns{x=first(Xs),z=first(Zs),y=first(Ys)}.
columns(Rows) ->
    Xs = [X || {X,_,_} <- Rows],
    Zs = [Z || {_,_,Z} <- Rows],
    Ys = [Y || {_,Y,_} <- Rows],
    {Xs,Zs,Ys}.
first([H|T]) -> loop(T,H).
loop([],A) -> A;
loop([H|T],A) ->
    N = combine(H,A),
    loop(T,N).
unchecked([H|T]) -> other(T,H).
other([],A) -> A;
other([H|T],A) ->
    N = combine(H,A),
    other(T,N).
combine(X,A) -> A-X.
pair(#columns{x=A,z=C}) -> combine(twice(A),twice(C)).
twice(A) -> A*2.

pages(stop,S) -> S;
pages({L,Cont},S) ->
    N = lists:foldl(fun(X,A) -> X+A end,S,L),
    pages(resume(Cont),N).
resume(C) -> C.

scan(done,S,A) ->
    case probe(S) of
        done -> closed = finish(S), A;
        K -> scan(K,S,A)
    end;
scan(K,S,A) ->
    Next = advance(S,K),
    Item = read_key(S,K),
    written = write_key(A,Item),
    scan(Next,S,A).
probe(reopen) -> again;
probe(_) -> done.
finish(bad_close) -> denied;
finish(_) -> closed.
advance(reopen,again) -> throw(retried);
advance(early,_) -> throw(first);
advance(_,_) -> done.
read_key(early,_) -> exit(second);
read_key(_,K) -> K.
write_key(bad_write,_) -> missing;
write_key(_,_) -> written.
