-module(cons_heads).
-export([route/2, swap/2, mark/2, splice/1]).
route(A,[{times,N}|T]) -> route(times(N,A),T);
route(A,[{add,N}|T]) -> route(add(N,A),T);
route(A,[{drop,N}|T]) -> route(drop(N,A),T);
route(A,[]) -> A.
add(N,A) -> A+N.
times(N,A) -> A*N.
drop(N,A) -> A-N.

splice([H|T]) when is_list(H) -> H ++ splice(T);
splice([H|T]) -> [H|splice(T)];
splice([]) -> [].

swap([{K,V}|T],X) ->
    if is_atom(X), X =:= K -> emit(V,ready);
       tuple_size(X) >= 1, element(1,X) =:= K -> pack(setelement(1,X,V));
       true -> swap(T,X)
    end;
swap([],X) -> X.

mark([{K,V}|T],X) ->
    if is_atom(X), X =:= K -> emit(V,held);
       tuple_size(X) >= 1, element(1,X) =:= K ->
           case X of
               {_,locked} -> emit(V,held);
               {_,open} -> emit(V,free);
               _ -> emit(V,free)
           end;
       true -> mark(T,X)
    end;
mark([],X) -> X.
emit(A,B) -> {tag,A,B}.
pack(T) -> {tuple,T}.
