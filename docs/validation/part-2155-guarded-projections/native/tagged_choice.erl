-module(tagged_choice).
-export([choose/2,helper/1,take/1]).
choose(a,X) when is_integer(X), X >= 0 -> true;
choose(a,{A,B}) when is_integer(A), A >= 1, is_integer(B), B >= 1 -> true;
choose(b,true) -> true;
choose(c,X) -> helper(X);
choose(d,X) -> take(X);
choose(e,true) -> true;
choose(_,_) -> false.
helper(X) -> is_list(X) orelse is_binary(X).
take(X) -> is_list(X).
