-module(fold_site).
-compile(inline).
-export([pass/2]).
pass(Items,Tag) ->
    Wrapped=lists:map(fun({A,B}) -> {A,B} end,Items),
    {Rows,Acc}=lists:mapfoldl(fun({K,V},Prev) -> {{K,V},[{Tag,K}|Prev]} end,[],Wrapped),
    Once=[tag(X,Acc) || X <- Acc],
    Twice=[tag(X,Once) || X <- Rows],
    [K || {K,_} <:- Twice].
tag(X,L) -> {X,L}.

