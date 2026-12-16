-module(predicate_scan).
-export([many/3,one/2,replace/2,open/3,check/1]).
many(Xs,true,D) -> scan_many(Xs,fun atom_key/1,D);
many(Xs,false,D) -> scan_many(Xs,fun list_key/1,D).
scan_many(Xs,F,D) -> [seek(element(2,X),F,D) || X <- Xs].
one(Xs,D) -> seek(Xs,fun atom_key/1,D).
seek([H|T],F,D) ->
    case F(H) of
        true -> H;
        false -> seek(T,F,D)
    end;
seek([],_,D) -> D.
replace(Xs,N) -> change(Xs,N,fun atom_key/1).
change(Xs,N,F) -> lists:map(fun(X) -> edit(X,N,F) end,Xs).
edit([H|T],N,F) ->
    case F(H) of
        true -> [N|T];
        false -> [H|edit(T,N,F)]
    end;
edit([],N,_) -> [N].
atom_key(A) when is_atom(A) -> true;
atom_key(_) -> false.
list_key(A) when is_list(A) -> true;
list_key(_) -> false.
open([H|T],F,D) ->
    case F(H) of
        true -> H;
        false -> open(T,F,D)
    end;
open([],_,D) -> D.
check(Xs) -> unproved(Xs,fun nonbool/1,none).
nonbool(_) -> unknown.
unproved([H|T],F,D) ->
    case F(H) of
        true -> H;
        false -> unproved(T,F,D)
    end;
unproved([],_,D) -> D.
