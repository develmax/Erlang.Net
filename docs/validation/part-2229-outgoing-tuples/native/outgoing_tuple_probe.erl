-module(outgoing_tuple_probe).
-export([submit/4,listen/3,repeat/3,build/5,store/2,collect/5]).
submit(P,A,B,C) -> store(P,{new,{args,A,B,C}}).
listen(P,A,B) when is_atom(A) -> store(P,{on,{name,A},B}).
repeat(P,A,B) -> store(P,{on,{name,A},B,A}).
build(A,B,C,D,E) -> collect(A,B,C,{pair,E,D,sets:new()},[]).
store(P,T) -> {P,T}.
collect(A,B,C,D,E) -> {A,B,C,D,E}.
