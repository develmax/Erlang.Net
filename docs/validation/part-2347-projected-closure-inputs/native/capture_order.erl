-module(capture_order).
-export([merge/3,check/4,unknown/4,reverse/3]).
merge(P,Q,{row,Left}) ->
    Items = lists:reverse(P),
    Right = lists:reverse(Q),
    lists:foldl(fun(I,A) -> add(I,Left,Right,A) end, [], Items).
reverse(P,Q,{row,Zed}) ->
    Items = lists:reverse(P),
    Alpha = lists:reverse(Q),
    lists:foldl(fun(I,A) -> add(I,Zed,Alpha,A) end, [], Items).
add(I,L,R,A) -> [{I,L,R}|A].
check(X,K,V,Vs) -> push(X orelse K == V orelse lists:member(K,Vs),K,V,Vs).
push(true,K,V,Acc) -> [{K,V}|Acc];
push(false,_,_,Acc) -> Acc.
unknown(X,K,V,Vs) -> open(X andalso V,K,V,Vs).
open(true,K,V,Acc) -> [{K,V}|Acc];
open(false,_,_,Acc) -> Acc.
