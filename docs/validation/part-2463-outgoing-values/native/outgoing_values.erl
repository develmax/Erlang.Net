-module(outgoing_values).
-export([run/4, setup/1, forward/2, decode/3, unknown/2, collect/5]).
-record(opts,{owner=self(),initial=[start],limit=3}).
-record(item,{id,first,second,rest}).
run(A,B,C,D) -> ?MODULE:collect(A,B,fun result/0,C,D).
result() -> ready.
setup(A) -> deliver(A,#opts{}).
deliver(A,B) -> {A,B}.
forward(X,A) -> send_fields(X,#item{first=A,second=X}).
send_fields(X,R) -> #item{first=F,second=S}=R, assemble(X,F,S,R).
decode(A,B,C) -> unpack(A,#item{id=B,first=A,second=C,rest=B},C).
unpack(A,R,C) -> #item{first=F,second=S,rest=T}=R, assemble(A,T,C,F,S).
unknown(X,R) -> #item{first=F,second=S}=R, assemble(X,F,S,R).
assemble(A,B,C,D) -> {A,B,C,D}.
assemble(A,B,C,D,E) -> {A,B,C,D,E}.
collect(A,B,F,C,D) -> {A,B,F(),C,D}.
