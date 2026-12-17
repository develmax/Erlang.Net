-module(tagged_prefix).
-export([run/1,duo/1,open/1]).
run(V) ->
 {K,X}=V,
 if K=:=gamma ->
    [<<0:2>>|a(X)];
    K=:=alpha ->
    [<<1:2>>|b(X)];
    K=:=beta ->
    [<<2:2>>|c(X)]
 end.
duo(V) ->
 {K,X}=V,
 if z=:=K -> [left|a(X)];
    a=:=K -> [right|b(X)]
 end.
open(V) ->
 {K,X}=V,
 if K=:=ok -> [ready|a(X)];
    is_atom(K) -> [atom|b(X)]
 end.
a(X) -> {a,X}.
b(X) -> [X].
c(X) -> put(last,X), X.
