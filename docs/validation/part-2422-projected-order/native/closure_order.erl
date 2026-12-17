-module(closure_order).
-export([run/1,each/1]).
run(Groups) ->
    lists:map(fun({_,Rows}) ->
                  [lists:flatten(X) || {_,{Items,_}} <- Rows, {X,_} <- Items]
              end,Groups).
each(Groups) ->
    lists:foreach(fun({_,Rows}) ->
                  [erlang:display(X) || {_,{_,Items}} <- Rows, {_,X} <- Items]
              end,Groups),
    done.
