-module(tag_returns).
-export([mixed/1,plain/1,distinct/1,protected/1]).
mixed(missing) -> missing;
mixed(empty) -> empty;
mixed({down,_}) -> down;
mixed({denied,_}) -> denied;
mixed({denied,_,_}) -> denied.
plain({down,_}) -> down;
plain({denied,_}) -> denied;
plain({denied,_,_}) -> denied.
distinct({down,_}) -> down;
distinct({denied,_}) -> denied;
distinct({denied,_,_}) -> refused.
protected(X) ->
    try plain(X) of V -> V catch error:function_clause -> missing end.
