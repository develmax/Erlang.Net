-module(field_calls).
-export([collect/1,pair/1,forward/1,twice/1]).
collect({data,A,B,C}) -> finish(A ++ B ++ lists:flatmap(fun unwrap/1,C)).
unwrap({item,V}) -> V.
finish(L) -> lists:usort(L).
pair({_,_,C}=T) -> {erlang:tuple_to_list(T),C}.
forward({_,_,C}=T) -> {lists:duplicate(1,T),C}.
twice({_,_,C}=T) -> {finish([T]),C}.
