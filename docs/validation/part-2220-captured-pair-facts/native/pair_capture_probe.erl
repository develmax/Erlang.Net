-module(pair_capture_probe).
-export([fold/3,open/5,shadow/2,mixed/2,direct/1]).
-record(bucket,{data}).
fold(_,none,S) -> S;
fold(Op,{_,_}=Pair,#bucket{data=D}=S) ->
    S#bucket{data=maps:fold(fun(K,Vs,A) -> check(Op,Pair,K,Vs,A) end,D,D)}.
check(Op,{_,Pid}=Pair,K,Vs,A) ->
    case lists:member(Pair,lookup(K,Pid)) of
        true -> store(K,A,[V || V <- Vs, keep(V,Op,Pair)]);
        false -> A
    end.
lookup(K,Pid) -> [{K,Pid}].
keep(V,Op,Pair) -> {V,Op}=:=Pair.
store(K,A,Vs) -> maps:put(K,Vs,A).
open(Op,{_,Pid}=Pair,K,Vs,A) -> {Op,Pair,lookup(K,Pid),Vs,A}.
shadow({_,_}=Pair,Rows) -> lists:map(fun(Pair) -> read(Pair) end,Rows).
read({X,Y}=Pair) -> {Pair,Y,X}.
mixed({_,_}=Pair,Rows) -> lists:map(fun(_) -> both(Pair) end,Rows).
direct(V) -> both(V).
both({X,Y}=Pair) -> {Y,Pair,X}.
