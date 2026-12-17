-module(record_selector).
-export([run/2,open/1,lookup/2]).
-record(item,{key,kind}).
run(#item{}=I,Props) -> {text(I),find(I,Props)}.
text(#item{kind=z}) -> "same";
text(#item{kind=a}) -> "same";
text(#item{kind=b}) -> "left";
text(#item{kind=c}) -> "right";
text(_) -> "other".
open(#item{kind=z}) -> "same";
open(#item{kind=a}) -> "same";
open(#item{kind=b}) -> "left";
open(_) -> "other".
find(#item{key=undefined},L) -> proplists:get_value(default,L);
find(#item{key=K},L) ->
    case proplists:get_value(K,L) of
        undefined -> proplists:get_value(default,L);
        V -> V
    end.
lookup(#item{key=undefined},L) -> proplists:get_value(default,L);
lookup(#item{key=K},L) ->
    case proplists:get_value(K,L) of
        undefined -> proplists:get_value(default,L);
        V -> V
    end.
