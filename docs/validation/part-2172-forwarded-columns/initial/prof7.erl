-module(prof7).
-export([build/1]).
build(A) -> known([{a,A},{b,A,b},{c,A}]).
known(L) -> lists:map(fun pair/1,L).
pair({Tag,X}) -> {Tag,X};
pair({Tag,X,b}) -> {Tag,X}.
