-module(offset_argument).
-export([run/1, unknown/2, escape/0]).
run(X) -> {add(X,4),add(X,7),sub(X,5),sub(X,9)}.
add(X,V) -> return(X,V,V+3).
sub(X,V) -> return(X,V,V-2).
unknown(X,V) -> return(X,V,V-2).
escape() -> fun indirect/2.
indirect(X,V) -> return(X,V,V-2).
return(A,B,C) -> {A,B,C}.
