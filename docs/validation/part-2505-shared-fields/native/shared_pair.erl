-module(shared_pair).
-export([run/3,keep/3,more/3]).
-record(box,{left,right,category}).
run(#box{left=L,right=R,category="active"},Data,false) ->
    lists:sublist(L,R,lists:sum(Data));
run(#box{left=L,right=R},_,_) -> lists:append(L,R).
keep(#box{left=L,right=L,category="active"},Data,false) ->
    lists:sublist(L,1,lists:sum(Data));
keep(#box{left=L,right=R},_,_) -> lists:append(L,R).
more(_,<<>>,_) -> empty;
more(_,[],_) -> empty;
more(#box{left=L,right=R,category="active"},Data,false) ->
    Count = lists:sum(Data),
    lists:sublist(L,R,Count);
more(#box{left=L,right=R}= _Box,Count,_) -> lists:sublist(L,R,Count).
