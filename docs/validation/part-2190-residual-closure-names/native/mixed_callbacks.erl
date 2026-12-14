-module(mixed_callbacks).
-export([invoke/2,hold/2]).
-compile([{inline,[helper/1]},inline]).
invoke(A,B) when is_integer(A) -> deliver(A,fun(X) -> X end,B).
hold(A,B) -> deliver(A,fun(X) -> {A,X} end,B).
deliver(skip,_,_) -> ignored;
deliver(A,F,B) when is_function(F,1) -> {helper(A),F(B)}.
helper(X) -> X.
