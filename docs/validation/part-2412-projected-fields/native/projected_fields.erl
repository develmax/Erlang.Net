-module(projected_fields).
-export([run/1,run/3,open/1]).
run(T) -> parts(wrap(T)).
run(T,K,L) -> parts(wrap(T),K,L).
wrap({T,Last}) -> {T,Last}.
parts({{{A,B,C},{D,E,F}},G}) ->
    deliver(row,[map(C),map(B),A,map(D),map(E),map(F),map(G)]).
parts({{{A,B,C},{D,E,F}},G},K,L) ->
    Prefix=lists:reverse(atom_to_list(K) ++ L),
    deliver(row,[Prefix,map(C),map(B),A,map(D),map(E),map(F),map(G)]).
open({{{A,B,C},{D,E,F}},G}) ->
    deliver(row,[map(C),map(B),A,map(D),map(E),map(F),map(G)]).
deliver(K,Items) -> {K,Items}.
map(fail) -> erlang:error(selected);
map(X) -> {v,X}.
