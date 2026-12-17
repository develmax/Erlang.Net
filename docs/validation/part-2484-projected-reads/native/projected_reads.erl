-module(projected_reads).
-export([run/1,reversed/1,other/1]).
run(L) -> [{K,get(K)} || {K,_,_} <- L].
reversed(L) -> [{erlang:get(K),K} || {_,K} <- L].
other(L) -> [{K,erase(K)} || {K,_} <- L].
