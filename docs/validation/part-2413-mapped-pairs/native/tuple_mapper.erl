-module(tuple_mapper).
-export([run/1,reverse/1]).
run(Items) -> [lists:duplicate(2,[A,B]) || {A,B} <- Items].
reverse(Items) -> [lists:duplicate(2,[B,A]) || {A,B} <- Items].
