-module(prefix_cursor).
-export([read/1,open/3]).
read(<<C:2,F:1,K:5,0:1,N:7,D:N/binary,R/binary>>) when K < 31 -> {F,C bsl 16 bor K,D,R};
read(<<C:2,1:1,K:5,1:1,0:7,R/binary>>) when K < 31 -> {2,C bsl 16 + K,R,<<>>};
read(<<C:2,F:1,K:5,1:1,L:7,N:L/unit:8,D:N/binary,R/binary>>) when K < 31 -> {F,C bsl 16 bor K,D,R};
read(<<C:2,F:1,31:5,0:1,K:7,0:1,N:7,D:N/binary,R/binary>>) -> {F,C bsl 16 bor K,D,R};
read(<<C:2,1:1,31:5,0:1,K:7,1:1,0:7,R/binary>>) -> {2,C bsl 16 bor K,R,<<>>};
read(<<C:2,F:1,31:5,0:1,K:7,1:1,L:7,N:L/unit:8,D:N/binary,R/binary>>) -> {F,C bsl 16 bor K,D,R};
read(<<C:2,F:1,31:5,1:1,A:7,0:1,B:7,X/binary>>) ->
    K=A bsl 7 bor B,
    {N,T}=size_of(X),
    <<D:N/binary,R/binary>>=T,
    {F,C bsl 16 bor K,D,R};
read(<<C:2,F:1,31:5,X/binary>>) ->
    {K,Y}=key(X),
    {N,T}=size_of(Y),
    <<D:N/binary,R/binary>>=T,
    {F,C bsl 16 bor K,D,R}.
size_of(<<1:1,0:7,T/binary>>) -> {unknown,T};
size_of(<<0:1,L:7,T/binary>>) -> {L,T};
size_of(<<1:1,S:7,L:S/unit:8,T/binary>>) -> {L,T}.
key(X) -> step(X,0,0).
step(<<0:1,B:7,T/binary>>,N,A) when N<12 ->
    K=A bsl 7 bor B,
    {K,T};
step(<<_:1,B:7,T/binary>>,N,A) when N<12 ->
    K=A bsl 7 bor B,
    step(T,N+1,K).
open(<<0:1,B:7,T/binary>>,N,A) when N<12 ->
    K=A bsl 7 bor B,
    {K,T};
open(<<_:1,B:7,T/binary>>,N,A) when N<12 ->
    K=A bsl 7 bor B,
    open(T,N+1,K).
