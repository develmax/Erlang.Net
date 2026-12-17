-module(cursor_input).
-export([run/1,open/1]).
run(<<_:1,T/bitstring>>) -> {H,_}=parts(T),relay(H).
parts(T) -> {T,ok}.
relay(B) -> scan(B, []).
open(B) -> plain(B, []).
scan(B, A) ->
    Pad=bit_size(B) band 7,
    {N,T}=case B of
        <<_:Pad,0:1,S:7,R/bitstring>> -> {S,R};
        <<_:Pad,1:1,0:1,M:14,U/bitstring>> -> {M,U};
        <<_:Pad,1:1,1:1,L:6,V/bitstring>> ->
            K=L*16384,
            {K,V}
    end,
    {Out,Rest}=take(N,T,A),
    if N>=16384 -> scan(Rest,Out);
       true -> {lists:reverse(Out),Rest}
    end.
take(0,B,A) -> {A,B};
take(N,B,A) -> {H,T}=one(B),take(N-1,T,[H|A]).
one(<<H,T/bitstring>>) -> {H,T}.
plain(B, A) ->
    Pad=bit_size(B) band 7,
    {N,T}=case B of
        <<_:Pad,0:1,S:7,R/bitstring>> -> {S,R};
        <<_:Pad,1:1,0:1,M:14,U/bitstring>> -> {M,U};
        <<_:Pad,1:1,1:1,L:6,V/bitstring>> ->
            K=L*16384,
            {K,V}
    end,
    {Out,Rest}=take(N,T,A),
    if N>=16384 -> plain(Rest,Out);
       true -> {lists:reverse(Out),Rest}
    end.
