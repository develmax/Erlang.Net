-module(filtered_source).
-export([pick/1,keep/1,open/1]).
pick(L) ->
    Rows=[{X,ok} || X <- L],
    [R || {A,_}=R <- Rows, A =/= none].
keep(L) ->
    Rows=lists:sort(L),
    [[A,":",B,"."] || {A,B} <- Rows].
open(L) -> [R || {A,_}=R <- L, A =/= none].
