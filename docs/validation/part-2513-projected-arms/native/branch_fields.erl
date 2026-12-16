-module(branch_fields).
-export([run/2,scaled/2]).
run({packet,X,none},Ctx) -> [start,first(X,Ctx),done];
run({packet,X,Y},Ctx) -> [start,first(X,Ctx),sep,second(Y,Ctx),done].
scaled({packet,X,none},Ctx) -> [first(X,Ctx,1,7),done];
scaled({packet,X,Y},Ctx) -> [first(X,Ctx,1,7),second(Y,Ctx)].
first(X,C) -> put(order,[first|get(order)]),{X,C}.
first(X,C,A,B) -> put(order,[first|get(order)]),{X,C,A,B}.
second(X,C) -> put(order,[second|get(order)]),{X,C}.
