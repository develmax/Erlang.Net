-module(pair_accum).
-export([run/2]).
run([{Key,Item}|Tail],Acc) ->
    case proplists:get_value(Item,[{a,{a,1}},{b,{b,2}},{c,unknown}]) of
        {a,Value} -> run(Tail,[{Key,Value}|Acc]);
        {b,Reason} -> {failed,{bad_item,Item,Reason}}
    end;
run([],Acc) -> {done,lists:reverse(Acc)}.
