-module(cursor_site).
-export([scan/1,open/3,drop/0,measure/1,peek/1,keep/1,retry/1]).
scan(X) -> advance(X,1,0).
advance([1|T],N,C) -> advance(T,N+1,C);
advance([2,1|T],N,_C) -> advance(T,N+1,0);
advance([2|T],N,_C) -> advance(T,N+1,0);
advance([3|T],N,C) -> advance(T,N,bump(C));
advance([4,_|T],N,C) -> advance(T,N,C+2);
advance([_|T],N,C) -> advance(T,N,C+1);
advance([],_,C) -> C.
bump(C) -> C-(C rem 4)+4.
open([1|T],N,C) -> open(T,N+1,C);
open([2|T],N,_C) -> open(T,N+1,0);
open([_|T],N,C) -> open(T,N,C+1);
open([],_,C) -> C.
drop() ->
    case get(active) of false -> done; _ ->
        case get(saved) of [_|T] -> put(saved,T); [] -> done end
    end.
measure({Key,Value,Tail}) ->
    if Value > 0 -> [{key,atom_to_list(Key)++"!"},{size,Value}|Tail];
       true -> Tail end;
measure(_) -> [].
peek([H|T]) when is_integer(H), H > 0 -> [H|peek(T)];
peek([]) -> [];
peek(X) -> erlang:display({bad,X}),exit(bad).
keep([H|T]) when is_integer(H), H > 0 -> [H|keep(T)];
keep([]) -> [];
keep(X) -> {bad,X}.
retry({A,B,C}) -> {A,B,keep(C)};
retry({A,B}) -> {A,keep(B)}.
