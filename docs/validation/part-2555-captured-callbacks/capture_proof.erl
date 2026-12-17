-module(capture_proof).
-export([direct/1,branch/1,unknown/1,wrong/1,shadow/1]).
direct(F) when is_function(F,2) -> fun(A,B) -> F(A,B) end.
branch(X) -> case X of F when is_function(F,1) -> fun(A) -> F(A) end; _ -> none end.
unknown(F) -> fun(A) -> F(A) end.
wrong(F) when is_function(F,2) -> fun(A) -> F(A) end.
shadow(F) when is_function(F,1) -> fun(F) -> F(ok) end.
