-module(terminal_fields).
-export([run/1,defaults/1,pairs/1]).
-record(problem,{type=bad,text,extra}).
-record(result,{error}).
-record(item,{id,compiled,opts=[]}).
run(B) when is_binary(B) ->
    try parse(B)
    catch throw:Reason -> #result{error=#problem{text=Reason}} end.
parse(<<0>>) -> throw(no);
parse(<<1>>) -> error(bad);
parse(B) -> B.
defaults(Items) ->
    Seed = [],
    {ok, Value} = lookup(Seed),
    First = #item{id=left,compiled=Value},
    Last = #item{id=right,compiled=Value},
    Items ++ [First,Last].
lookup([]) -> get(lookup).
pairs([Key,Val|Rest]) -> [{convert(Key),Val}|pairs(Rest)];
pairs([]) -> [].
convert(Key) -> put(last,Key),{key,Key}.
