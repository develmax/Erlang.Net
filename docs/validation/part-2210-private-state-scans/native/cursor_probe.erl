-module(cursor_probe).
-export([read/2,open/4,labels/1]).
read([], A) -> {lists:reverse(A), none};
read(L=[5|_], A) -> {lists:reverse(A)++L, aside};
read([8|T], A) -> {T, split(lists:reverse(A), 2, [], [])};
read([H|T], A) -> read(T,[H|A]).
split([], 2, A, []) -> {lists:reverse(A), missing};
split([], 4, A, X) -> {X,lists:reverse(A)};
split([1|_], 2, [], []) -> bad;
split([1|T], 2, A, []) -> split(T,4,[],lists:reverse(A));
split([H|T], S, A, X) -> split(T,S,[H|A],X).
open([], 2, A, []) -> {lists:reverse(A), missing};
open([], 4, A, X) -> {X,lists:reverse(A)};
open([1|_], 2, [], []) -> bad;
open([1|T], 2, A, []) -> open(T,4,[],lists:reverse(A));
open([H|T], S, A, X) -> open(T,S,[H|A],X).
labels(L) ->
    case flags(L,[],0,[],[]) of
        {R,Parts,[2,2]} -> {R,lists:reverse(lists:append(Parts))};
        {R,Parts,[_X|_T]} -> {R,lists:append(lists:reverse(Parts))}
    end.
flags([X|T],P,N,L,S) when 10=<X,X=<15 ->
    flags(T,[X|P],N bor 2,L,S);
flags([X|T],P,N,L,S) when 30=<X,X=<35; 20=<X,X=<25 ->
    flags(T,[X|P],N bor 8,L,S);
flags([4|T],P,N,L,S) when N=/=0 ->
    flags(T,[4|P],N,L,S);
flags([5|T],P,N,L,S) when N=/=0 ->
    flags(T,[],0,[[6],P|L],[N|S]);
flags(T,P,N,L,S) -> {T,[P|L],[N|S]}.
