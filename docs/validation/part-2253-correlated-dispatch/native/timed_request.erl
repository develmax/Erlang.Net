-module(timed_request).
-export([wait_for/3,start/2,finish/2,each/2]).
-record(box,{extra,n,active,names,tail}).
wait_for(Token,Work,Limit) ->
    Timer=prepare(Token,Limit),
    Ref=erlang:monitor(process,timed_request),
    receive
        {Token,yes} ->
            release(Timer),
            erlang:demonitor(Ref,[flush]),
            {success,run(Work)};
        {Token,expired=T} -> T;
        {'DOWN',Ref,process,_Pid,_Reason}=Msg -> Msg
    end.
prepare(X,Y) -> {X,Y}.
release(T) -> put(timer,T).
run(X) -> {ran,X}.
each(N,List) -> walk(fun(X) -> put(seen,X) end,N-2,List).
walk(_,0,_) -> done;
walk(F,N,L) ->
    F(lists:last(L)),
    walk(F,N-1,lists:droplast(L)).
start({P,K,X,Y},#box{}=Box) ->
    add(X>=Y,Y,{P,X},K,X,Y,Box).
add(false,_,_,_,_,_,S) -> {denied,limit,S};
add(true,T,From,Name,Req,Delay,#box{n=N,active=A,names=B}=S) ->
    R=make_ref(),
    W=worker(R,Req,prepare(Delay,T)),
    M=erlang:monitor(process,W),
    {ok,S#box{n=N+2,active=put_item(M,{Name,convert(From)},A),names=put_item(Name,combine(T,{W,R}),B)}}.
worker(_,_,_) -> self().
put_item(K,V,D) -> maps:put(K,V,D).
combine(T,P) -> {T,P}.
convert({keep,_}=X) -> X;
convert({drop=D,From}) -> erlang:put(From,done),D.
finish({closed,R,worker,Pid,Reason},#box{n=N,active=A,names=B}=S) ->
    {K,Who}=lookup(R,A),
    notify(Who,run(Reason)),
    S#box{n=N-2,active=maps:remove(R,A),names=done(lookup(K,B),Pid,Reason,K,B)};
finish(Msg,S) ->
    erlang:put(warning,{bad,event,[Msg]}),
    S.
notify(Who,Val) -> put(seen,{Who,Val}).
done(_,_,_,K,B) -> maps:remove(K,B).
lookup(K,D) -> maps:get(K,D).
