-module(digits).
-export([pack/3,run/4]).
pack(S,N,Max) -> scan(S,N,Max-N,length(S)).
scan([],0,_,_) -> empty;
scan([],P,_,_) -> exit({short,P});
scan(S,0,_,_) -> exit({long,S});
scan([7|S],P,X,Y) -> scan(S,P-2,X,Y);
scan([4|S],P,X,Y) -> scan(S,P-2,X,Y);
scan([6],P,X,Y) -> a(P-2,X,Y);
scan([3],P,X,Y) -> b(P-2,X,Y);
scan([V|_],P,_,_) -> exit({bad,{P-2,V}}).
a(A,B,C) -> {a,A,B,C}.
b(A,B,C) -> {b,A,B,C}.
run(N,N,X,_) -> {same,ok,X bsl N};
run(N,M,X,Y) when N > M -> {above,ok,[Y],N-M,X bsl M};
run(N,M,X,_) -> {below,ok,M-N,X bsl N}.
