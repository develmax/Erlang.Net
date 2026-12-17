-module(known_fun).
-export([run/1,captured/2,choose/2,public/2]).
run(X) -> work(X, fun(A) -> lists:reverse(A) end, fun(B) -> lists:sort(B) end).
captured(X,Y) -> keep(X, fun(A) -> lists:append(A,Y) end).
choose(a,X) -> multiple(X,fun(A) -> lists:reverse(A) end);
choose(b,X) -> multiple(X,fun(B) -> lists:sort(B) end).
work(X,F,G) ->
    T=lists:reverse(X),
    lists:append(T,lists:seq(1,2)),
    lists:append(F(T), [3]),
    lists:append(G(T), [4]),
    lists:append(lists:reverse(X),T).
keep(X,F) ->
    T=lists:reverse(X),
    lists:append(F(T),[5]),
    lists:append(T,F(X)).
multiple(X,F) ->
    T=lists:reverse(X),
    lists:append(F(T),[6]),
    lists:append(T,F(X)).
public(X,F) ->
    T=lists:reverse(X),
    lists:append(F(T),[7]),
    lists:append(T,F(X)).
