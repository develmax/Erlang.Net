-module(stack_columns).
-export([entry/2, column/2, closed/0]).
-compile({inline,[reduce/1,extract/1]}).
entry(X,Y) -> step(a,k,X,Y,1,2,3).
column(X,Y) -> take(a,k,X,Y,1,2,3).
closed() -> step(a,k,[p,q],[[a],b],1,2,3).
step(_,K,States,Data,T,Ts,S) ->
    [_|Rest]=States,
    New=reduce(Data),
    finish(hd(Rest),K,Rest,New,T,Ts,S).
take(_,K,States,Data,T,Ts,S) ->
    New=extract(Data),
    finish(hd(States),K,States,New,T,Ts,S).
reduce([A,B|Tail]) -> [begin [B|A] end | Tail].
extract([A|Tail]) -> [begin {_,X}=A,{word,X,[]} end | Tail].
finish(Value,K,Rest,New,T,Ts,S) -> {Value,K,Rest,New,T,Ts,S}.
