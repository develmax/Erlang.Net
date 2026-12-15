-module(nested_rows).
-export([apply_rows/1,strict_rows/1]).
apply_rows(Groups) ->
    lists:map(fun({_,Rows}) ->
                  [lists:flatten(X) || {_,{Items,_}} <- Rows, {X,_} <- Items]
              end,Groups).
strict_rows(Groups) ->
    lists:map(fun({_,Rows}) ->
                  [lists:flatten(X) || {_,{Items,_}} <- Rows, {X,_} <:- Items]
              end,Groups).
