-module(live_pair).
-export([gap/2,saved/2,with_tag/2,reject/2]).
gap({A,B,_,_},T) -> setelement(A,T,B).
saved({A,B},S) -> {join(A,B),S}.
with_tag({row,A,B},S) -> {join(A,B),S}.
reject({row,A,B},S) -> {join(A,B),S};
reject(_,S) -> {error,S}.
join(A,B) -> {A,B}.
