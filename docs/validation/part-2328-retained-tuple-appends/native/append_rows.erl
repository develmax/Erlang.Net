-module(append_rows).
-export([collect/4]).
collect([],Vals,_,Acc) ->
    lists:reverse(Vals) ++ Acc;
collect([{Key,stop,N}],Vals,K,Acc) ->
    finish(Key,N,Vals,K,Acc);
collect([{Key,add,N}|Rs],Vals,K,Acc) ->
    {Front,Remaining,Next}=split(Key,N,Vals,K,[]),
    collect(Rs,Remaining,Next,Front++Acc);
collect(Rows,_,_,_) -> exit({bad,Rows}).
finish(A,B,C,D,E) -> {A,B,C,D,E}.
split(A,B,[C|Cs],D,E) -> {[{A,B,C}|E],Cs,D+1}.
