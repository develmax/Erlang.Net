-module(tail_fields_probe).
-export([submit/4,listen/3,repeat/3,build/5,store/2,collect/5]).
-record(args,{a,b,c}).
-record(pair,{x,y,z}).
submit(P,A,B,C) -> store(P,{new,#args{a=A,b=B,c=C}}).
listen(P,A,B) when is_atom(A) -> store(P,{on,{name,A},B}).
repeat(P,A,B) -> store(P,{on,{name,A},B,A}).
build(A,B,C,D,E) -> S=#pair{x=E,y=D,z=sets:new()}, collect(A,B,C,S,[]).
store(P,T) -> {P,T}.
collect(A,B,C,D,E) -> {A,B,C,D,E}.
