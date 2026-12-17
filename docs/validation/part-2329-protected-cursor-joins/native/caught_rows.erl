-module(caught_rows).
-export([split/4]).
split(_,[7],[],A) -> lists:reverse(A);
split(_,[X],[],A) -> exit({outer,{unused,X,A}});
split(_,Xs,[],A) -> exit({outer,{unused,Xs,A}});
split(P,Xs,[N|Ns],A) ->
    case catch read(P,Xs,N,[]) of
        {V,Ys,Q} -> split(Q,Ys,Ns,[V|A]);
        {'EXIT',{outer,{U,R,T,B}}} ->
            exit({detail,{P,U,Xs,R,N,Ns,T,A,B}})
    end.
read(P,[H|T],normal,[]) -> {H,T,P};
read(_,_,stop,[]) -> exit({outer,{a,b,c,d}});
read(_,_,_,_) -> unknown.
