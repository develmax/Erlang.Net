-module(reverse_shape).
-export([input/2]).
input(pair,X) -> pick({X,ok});
input(atom,_) -> pick(stop);
input(list,X) -> pick(lists:reverse([X])).
pick({Tag,_}) -> Tag;
pick({_,_,V}) -> V.
