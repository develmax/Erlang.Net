-module(field_order).
-export([many/1,tail/1]).
many(V)->[f(element(2,V)),f(element(4,V)),f(element(3,V))|f(element(5,V))].
tail(V)->[f(element(2,V)),f(element(4,V)),f(element(3,V))].
f(X)->{x,X}.
