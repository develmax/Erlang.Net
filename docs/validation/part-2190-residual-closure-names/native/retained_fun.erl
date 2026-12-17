-module(retained_fun).
-export([wrap/1,select/1,combine/2,call/2]).
-compile(no_inline).
wrap(X) -> fun(Y) -> fun(Z) -> {X,Y,Z} end end.
select(N) when is_integer(N) -> call(fun(X) -> X end,N).
combine(_,skip) -> none;
combine(X,Y) -> call(fun(V) -> {X,V} end,Y).
call(F,V) when is_function(F,1) -> F(V);
call(_,V) -> {ignored,V}.
