-module(state_rows).
-export([go/3,choose/2,fresh/4]).
go(T,D,S) -> Fixed=4, write(T,D,Fixed,S).
write(T,D,4,#{state:=#{cached:=C,number:=N,entry:={row,I,_,L}}=M}=S) ->
    Args=[D,T],
    Out=apply_row(C,Args,N,I,L),
    {finish(done,{3,5},Out),S#{state:=M#{number:=N+2}}};
write(T,D,4,#{state:=#{entry:={row,I,K,L},number:=N,options:={policy,_,A,8}}=M}=S) ->
    Args=[D,T],
    Mode=?MODULE:choose(A,byte_size(K)),
    C=?MODULE:fresh(Mode,K,L,true),
    Out=apply_row(C,Args,N,I,L),
    {finish(done,{3,5},Out),S#{state:=M#{number:=N+2,cached=>C}}};
write(T,D,4,#{state:=#{number:=N,options:={policy,<<1>>,_,_}}=M}=S) ->
    {finish(T,{3,5},D),S#{state:=M#{number:=N+2}}}.
apply_row(C,Args,N,I,L) -> {C,Args,N,I,L}.
finish(T,V,D) -> {T,V,D}.
choose(A,B) -> {A,B}.
fresh(A,K,L,X) -> {A,K,L,X}.
