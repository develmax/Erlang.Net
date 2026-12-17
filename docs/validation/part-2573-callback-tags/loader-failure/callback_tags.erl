-module(callback_tags).
-export([copied/1,unrelated/2,arity/2,choose/3,remote/2,invoke/2,any/2,open/3,hidden/2,forward/1]).
choose(a,L,C) -> each(L,fun pair/2,C);
choose(b,L,C) -> each(L,fun reverse/2,C).
each(L,F,C) -> [F(I,C) || I <- L].
pair(I,C) -> {I,C}.
reverse(I,C) -> {C,I}.
remote(L,C) -> each_remote(L,fun lists:duplicate/2,C).
each_remote(L,F,C) -> [F(I,C) || I <- L].
copied(F) when is_function(F,0) -> F();
copied(_) -> wrong.
unrelated(G,F) when is_function(G,1) -> F(G);
unrelated(_,_) -> wrong.
arity(V,F) when is_function(F,2) -> F(V);
arity(_,_) -> wrong.
invoke(V,F) when is_function(F,1) -> F(V);
invoke(_,_) -> wrong.
any(V,F) when is_function(F) -> F(V);
any(_,_) -> wrong.
open(L,F,C) -> [F(I,C) || I <- L].
hidden(L,K) -> apply_all(L,fun(I) -> {I,K} end).
apply_all(L,F) -> [F(I) || I <- L].
forward(L) -> through(fun erlang:is_atom/1,L).
through(F,L) -> {ok,[F(I) || I <- L]}.
