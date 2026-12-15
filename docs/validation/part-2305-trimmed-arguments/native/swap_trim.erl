-module(swap_trim).
-export([render/3,keep/3,route/2,build/2]).
render(A,B,C) -> atom_to_list(A) ++ ":" ++ pair(B,C).
keep(A,B,C) -> {atom_to_list(A),pair(B,C),C}.
pair(B,C) -> atom_to_list(B) ++ integer_to_list(C).
route(K,{X,Y,Z}) -> route(K,X,Y,Z);
route(K,V) -> swap_trim:build(fallback,[K,V]).
route(one,X,Y,Z) -> "a" ++ render(X,Y,Z);
route(two,X,Y,Z) -> "abcde" ++ render(X,Y,Z);
route(three,X,Y,Z) -> "abcd" ++ render(X,Y,Z).
build(K,L) -> {K,L}.
