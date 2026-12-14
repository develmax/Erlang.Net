-module(prof5).
-export([build/1]).
build(A) -> known(case A of a -> [a]; _ -> [] end).
known(L) -> lists:map(fun pair/1,L).
pair({Tag,X}) -> {Tag,X};
pair({Tag,X,b}) -> {Tag,X}.
