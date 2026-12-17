-module(list_carry).
-export([run/3,source/0]).
run(Rows,Drop,Setting) ->
    lists:foldl(fun({M,L},A) -> keep(M,L--Drop,Setting,A) end,[],Rows).
source() -> src.
keep(_,[],_,Acc) -> Acc;
keep(M,L,S,Acc) -> push(M:source(),L,S,Acc).
push(Name,Values,Flag,Acc) -> [{Name,Values,Flag}|Acc].
