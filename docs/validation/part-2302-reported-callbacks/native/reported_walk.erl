-module(reported_walk).
-export([run/1,walk/4]).
-record(key,{info,id}).
-record(state,{entries=#{},seen=sets:new(),temp=none}).
run({#key{id={X,Y}}=K,Input}) ->
    try
        put(probe,0),
        {Result,_}=reported_walk:walk(fun enter/2,fun leave/2,#state{},Input),
        erase(probe),
        {K,Result}
    catch
        Class:Reason:Stack ->
            report(context,[X,Y]),
            erlang:raise(Class,Reason,Stack)
    end.
enter(X,S) -> {X,S}.
leave(X,S) -> {X,S}.
walk(_,_,_,bad) -> invalid;
walk(_,_,_,failed) -> throw(aborted);
walk(A,B,S,X) -> {V,T}=A(X,S),B(V,T).
report(Key,Values) -> put(Key,Values).
