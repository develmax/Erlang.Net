-module(tuple_fields).
-export([read/2,project/2,alias/2,build/2,callback/0]).
read({A,_,_},{_,D}) -> tuple_fields:build(read,[A,D]).
project({A,B,C},{D,E}) -> tuple_fields:build(project,[combine(A,B,C),D,E]).
combine(A,B,C) -> {A,B,C}.
alias({A,_},{A,D}) -> tuple_fields:build(alias,[A,D]).
build(Tag,Items) -> {Tag,Items}.
callback() -> fun({_,A},{B,_,C}) -> tuple_fields:build(callback,[A,B,C]) end.
