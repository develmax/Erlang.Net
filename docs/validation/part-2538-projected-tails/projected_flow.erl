-module(projected_flow).
-export([table/4,miss/1,alias/1,each/2,fold/2]).
table(A,K,B,C) ->
    X = if K =:= a -> a; K =:= b -> d; K =:= c -> c end,
    Y = if K =:= a -> a; K =:= b -> d; K =:= c -> e end,
    finish(A,X,Y,B,C).
miss(K) ->
    X = if K =:= a -> a; K =:= b -> d; K =:= c -> c end,
    Y = if K =:= a -> a; K =:= b -> d end,
    finish(X,Y,X,Y,X).
alias(K) when K =:= "x" ->
    A=K, B="first", C="", D="", finish(K,A,B,C,D);
alias(K) when K =:= "y" ->
    A=K, B=K, C="", D="", finish(K,A,B,C,D).
each(F,Rows) ->
    G=fun({A,B,C})-> lists:foldl(F,none,[A,B,C]);
         (Bad)-> fail({wrong,Bad}) end,
    lists:map(G,Rows).
fold(F,{A,B,C,D}) when is_atom(B) -> lists:foldl(F,none,[A,B,C,D]);
fold(F,{A,B,C,D}) when is_integer(C) ->
    E=code:get_mode(), P={B,C}, fold(F,{A,E,P,D});
fold(_F,{_A,B,C,_D}) -> fail({bad,{B,C}});
fold(F,{A,B,C,D,E}) ->
    P={C,D}, fold(F,{A,B,P,E});
fold(_F,Bad) -> fail({wrong,Bad}).
finish(A,B,C,D,E) -> {A,B,C,D,E}.
fail(X) -> X.
