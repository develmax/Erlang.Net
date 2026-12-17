-module(nested_predicate).
-export([run/2,keep/2]).
run(Rows,Key) -> lists:filter(fun({{X,_},_}) -> X =/= Key end,Rows).
keep(Rows,Key) -> lists:filter(fun({{X,X},_}) -> X =/= Key end,Rows).
