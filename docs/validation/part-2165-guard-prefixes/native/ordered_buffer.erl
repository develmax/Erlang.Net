-module(ordered_buffer).
-export([push/2,count/2,drop/3,add/4,read/3,valid/2]).
-record(item,{key,stamp,id}).
-record(buf,{callback,data,limit,check,order}).
push({append,#item{key=K,stamp=T}=Old},#buf{callback=C,data=D,limit=M,check=P,order=Q}=S) ->
    Id={T,erlang:unique_integer([monotonic])},
    New=Old#item{id=Id},
    Next=case count(C,D) of
        M ->
            {_,Prev,Q1}=gb_trees:take_smallest(Q),
            D1=drop(C,D,Prev),
            Q2=gb_trees:insert(Id,K,Q1),
            D2=add(C,D1,K,New),
            S#buf{data=D2,order=Q2};
        N when N>0 ->
            {_,Prev,Q1}=gb_trees:take_smallest(Q),
            V=read(C,D,Prev),
            case valid(V,P) of
                true ->
                    D2=add(C,D,K,New#item{stamp=T}),
                    S#buf{data=D2,order=gb_trees:insert(Id,K,Q)};
                false ->
                    D1=drop(C,D,Prev),
                    D2=add(C,D1,K,New#item{stamp=T}),
                    S#buf{data=D2,order=gb_trees:insert(Id,K,Q1)}
            end;
        0 ->
            D2=add(C,D,K,New#item{stamp=T}),
            S#buf{data=D2,order=gb_trees:insert(Id,K,Q)}
    end,
    {done,Next}.
count(_,D) -> length(D).
drop(_,D,K) -> lists:keydelete(K,1,D).
add(_,D,K,V) -> [{K,V}|D].
read(_,D,K) -> lists:keyfind(K,1,D).
valid(_,P) -> P.
