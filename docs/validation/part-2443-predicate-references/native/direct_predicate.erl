-module(direct_predicate).
-export([run/1,project/1,deep/1,positive/1,accept/1,tagged/1,keep/1]).
run(X) -> pick(X,fun accept/1,none).
project(X) -> pick(element(2,X),fun positive/1,none).
deep({outer,_,{inner,X}}) -> pick(element(2,X),fun accept/1,none).
tagged({outer,A,{inner,A}}) -> pick(A,fun accept/1,none).
keep(X) -> pick(X,fun(Y)-> X =:= Y end,none).
pick(X,F,D) -> case F(X) of true -> X; false -> D end.
accept(X) when is_atom(X) -> true;
accept(_) -> false.
positive(X) when is_list(X) -> true;
positive(_) -> false.
