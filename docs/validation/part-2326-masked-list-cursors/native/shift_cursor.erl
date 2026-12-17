-module(shift_cursor).
-export([take/4]).
take(P,S,0,Acc) ->
    {lists:reverse(Acc),S,P};
take(3,[_|S],N,Acc) ->
    take(0,S,N,Acc);
take(P,[H|T],N,Acc) ->
    Next = [flag(H band 4)|Acc],
    take(P+1,[((H bsl 1) band 7)|T],N-1,Next);
take(P,S,N,Acc) ->
    exit({short,{P,S,N,Acc}}).
flag(0) -> low;
flag(4) -> high.
