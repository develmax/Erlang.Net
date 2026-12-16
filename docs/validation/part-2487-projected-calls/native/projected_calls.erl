-module(projected_calls).
-export([run/1,other/1,keep/1]).
run(L) -> put(size,length(L)),[step(I) || {I,_} <- L].
other(L) -> put(size,length(L)),[erlang:atom_to_list(I) || {_,I,_} <- L].
keep(L) -> put(size,length(L)),[{step(I),J} || {I,J} <- L].
step(I) -> {step,I}.
