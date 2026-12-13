-module(arithmetic_test).
-export([limit/3,adjust/1,pick/1,check/1,probe/1,decision/1,read/3]).
-record(state,{a,b,c}).
limit(A,B,C)->V=A*B-C,if V<4->4;true->V end.
adjust(skip=V)->V;
adjust(hold=V)->V;
adjust(X) when is_integer(X)->X+3.
pick(A) when A=:=never->{A,no};
pick(A) when is_integer(A),A>=2->{A,yes};
pick(A) when is_record(A,state)->decision(A).
decision(V)->{record,V}.
check(#state{a=A,b=B,c=C})->
    ?MODULE:probe(A) andalso ?MODULE:probe(B) andalso decision(C);
check(S)->?MODULE:probe(S).
probe(X)->X.
read(B,Acc,start) when is_binary(B),byte_size(B)<2->{partial,{B,Acc,start}};
read(<<X,45,Rest/binary>>,Acc,start)->read(Rest,[45,X|Acc],{X});
read(<<13,X,32,Rest/binary>>,Acc,{X})->read(Rest,[32,X,13|Acc],last);
read(<<13,X>>=In,Acc,{X})->{partial,{In,Acc,{X}}};
read(<<13>>=In,Acc,{_}=State)->{partial,{In,Acc,State}};
read(<<>>=In,Acc,{_}=State)->{partial,{In,Acc,State}};
read(<<Byte,Rest/binary>>,Acc,{_}=State)->read(Rest,[Byte|Acc],State);
read(<<13,10>>,Acc,last)->{ok,lists:reverse([10,13|Acc]),<<>>};
read(<<13,10,R/binary>>,Acc,last)->{ok,lists:reverse([10,13|Acc]),R};
read(<<13>>=In,Acc,last)->{partial,{In,Acc,last}};
read(<<>>=In,Acc,last)->{partial,{In,Acc,last}};
read(<<Byte,Rest/binary>>,Acc,last)->read(Rest,[Byte|Acc],last).
