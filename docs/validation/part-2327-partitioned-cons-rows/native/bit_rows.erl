-module(bit_rows).
-export([accept/4,deny/4]).
accept(L,C,R,E) -> scan(true,L,C,R,E).
deny(L,C,R,E) -> scan(false,L,C,R,E).
scan(_,[],0,0,E) -> {end_of_data,no,E};
scan(_,[],0,R,E) -> {remaining,no,R,E};
scan(_,L,C,0,E) -> {full,no,L,C,E};
scan(W,[8|L],C,R,E) ->
    scan(W,L,C-1,R-1,E bsl 1);
scan(W,[9|L],C,R,E) ->
    scan(W,L,C-1,R-1,(E bsl 1)+1);
scan(true,[3],C,R,E) -> finish(C,R,E,3);
scan(true,[6],C,R,E) -> finish(C,R,E,6);
scan(false,[3],C,R,_) -> exit({denied,{3,C,R}});
scan(false,[6],C,R,_) -> exit({denied,{6,C,R}});
scan(_,[V|_],C,R,_) -> exit({invalid,{C,R,V}}).
finish(A,B,C,D) -> {A,B,C,D}.
