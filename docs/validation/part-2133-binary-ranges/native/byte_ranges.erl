-module(byte_ranges).
-export([apply_positions/4,read/2,write/2,signed_value/2,up/1,rounded/2,strict/1,local/1,other/1,
         positions/3,change/2,either/2,both/2,overlap/2]).
read(B,N)->
    O=N bsr 3, S=7-(N band 7),
    <<_:O/binary,V:8,_/binary>>=B,
    (V bsr S) band 1 =:= 0.
write(B,N)->
    O=N bsr 3, S=7-(N band 7),
    <<A:O/binary,V:8,Z/binary>>=B,
    <<A/binary,(V bor (1 bsl S)):8,Z/binary>>.
apply_positions(B,E,K,M)->L=positions(E,K,M),reduce(B,L).
reduce(B,[])->B;
reduce(B,[H|T])->reduce(store(B,H),T).
store(B,N)->
    O=N bsr 3, S=7-(N band 7),
    <<A:O/binary,V:8,Z/binary>>=B,
    <<A/binary,(V bor (1 bsl S)):8,Z/binary>>.
signed_value(B,N)->
    O=N bsr 3, S=7-(N band 7),
    <<_:O/binary,V:8/signed,_/binary>>=B,
    (V bsr S) band 1 =:= 1.
up(X)->math:ceil(X).
local(X)->erlang:ceil(X).
other(X)->other_math:ceil(X).
rounded(K,M)->
    S=round(math:floor(M/4)),
    B=binary:copy(<<7>>,S),
    #{k=>K,m=>M,data=>B}.
strict(#{size:=M,data:=D}=Map)->
    S=round(math:ceil(M/2)),
    B=binary:copy(<<1>>,S),
    Map#{data:=B,last:=D}.
positions(E,K,M)->
    A=erlang:phash2({E,first},M),
    B=erlang:phash2({E,next},M),
    generate(A,B,K,M,[]).
generate(_,_,0,_,R)->R;
generate(A,B,K,M,R)->
    V=(A+(K-1)*B) rem M,
    generate(A,B,K-1,M,[V|R]).
change(#{data:=D,key:=K}=Map,X)->H=seed(X,K), V=join(D,H), Map#{data=>V}.
seed(X,K)->[X,K].
join(D,H)->{D,H}.
either(#{a:=A,b:=B,k:=K},X)->H=seed(X,K),
    lists:all(fun(P)-> P=:=A end,H) orelse lists:any(fun(P)-> P=:=B end,H).
both(#{a:=A,b:=B,k:=K},X)->H=seed(X,K),
    lists:all(fun(P)-> P=:=A end,H) andalso lists:any(fun(P)-> P=:=B end,H).
overlap(#{a:=A,k:=K},X)->H=seed(X,K),
    lists:all(fun(P)-> P=:=A end,H) orelse lists:any(fun(P)-> P=:=A end,H).
