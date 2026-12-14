-module(map_intervals).
-export([format/2, report/2, open/3, nested/2, keep/2, before/2, fail/2]).
format(F,A) -> deliver(event,#{kind=>{a,b},format=>F,args=>A},meta(info)).
report(T,R) -> deliver(urgent,#{kind=>{x,y},report=>R},meta(urgent,T)).
nested(T,K) -> meta(T,K).
meta(T) -> meta(T,none).
meta(T,K) -> enter(T,K,#{callback=>fun callback/1}).
enter(T,none,M) -> M#{key=>#{tag=>T}};
enter(T,K,M) -> done(T,K,M#{key=>#{tag=>T,type=>K}}).
open(T,none,M) -> M#{key=>#{tag=>T}};
open(T,K,M) -> done(T,K,M#{key=>#{tag=>T,type=>K}}).
done(_,_,M) -> M.
deliver(A,B,C) -> {A,B,C}.
callback(A) -> {ok,A}.
keep(X,Y) -> deliver(X,#{data=>X},meta(Y)).
before(X,Y) -> deliver(event,meta(X),#{data=>Y}).
fail(X,Y) -> deliver(event,#{data=>check(X)},check(Y)).
check({bad,E}) -> error(E);
check(V) -> V.
