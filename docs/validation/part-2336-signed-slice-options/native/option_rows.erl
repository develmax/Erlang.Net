-module(option_rows).
-export([parse/1]).
parse(L) -> scan(L,{none,false,[]}).
scan([],{A,B,C}) -> {A,B,C};
scan([{pair,{X,Y}}|T],{_,B,C}) -> scan(T,{{X,Y},B,C});
scan([flag|T],{A,_,C}) -> scan(T,{A,true,C});
scan([{raw,N}|T],{A,B,_}) -> scan(T,{A,B,N});
scan(_,_) -> throw(bad_option).
