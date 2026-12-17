-module(list_columns).
-export([read/1,make/1,contains/2,helper/1]).
read([9|Rest]) -> helper(Rest).
helper(X) -> {ok,X}.
make([tag=T|Rest]) ->
    [T|lists:foldl(fun combine/2, Rest, [a,b])].
combine(X,Acc) -> [X|Acc].
contains([Needle|More],Text) ->
    case re:run(Text,Needle,[{capture,none}]) of
        match -> true;
        _ -> contains(More,Text)
    end;
contains([],_) -> false.
