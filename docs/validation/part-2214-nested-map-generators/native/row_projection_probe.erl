-module(row_projection_probe).
-export([split/1,keep/1,unchecked/1]).
split(Dict) ->
    [{K, R} || {K,Vs} <- maps:to_list(Dict),
               R <- [[{H,T} || [H|T] <- Vs]]].
keep(Dict) ->
    [{K,R} || {K,Vs} <- maps:to_list(Dict),
              R <- [[V || {_,_} = V <- Vs]]].
unchecked(Pairs) ->
    [{K,R} || {K,Vs} <- Pairs,
              R <- [[V || {_,_} = V <- Vs]]].
