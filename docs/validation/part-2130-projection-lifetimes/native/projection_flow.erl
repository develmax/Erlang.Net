-module(projection_flow).
-export([lookup/2,request/1,post/1,scan/2,prefix/1,unknown/1,advance/1,start/0,
         entry/2,overlap/1,guarded/1,select/2,strict/1,refresh/2]).
lookup(L,K) ->
    case lists:keyfind(K,1,L) of
        false -> missing;
        {K,N} when N =< 2 -> K;
        {K,N} when N > 2 -> list_to_atom(lists:concat([K,N-2]))
    end.
scan([],K) -> K;
scan([{K,D}|_],K) -> list_to_atom(lists:concat([K,D]));
scan([_|T],K) -> scan(T,K).
refresh(L,K) ->
    case lists:keyfind(K,1,L) of
        false -> [{K,2}|L];
        {K,N} -> T=lists:keydelete(K,1,L), [{K,N+2}|T]
    end.
request(A) ->
    P=get(worker), R=monitor(process,P), P ! {self(),A},
    receive {answer,V} -> V; {'DOWN',R,process,P,Why} -> error({stopped,Why}) end.
post(A) -> get(worker) ! {self(),A}, ok.
start() ->
    Me=self(),
    case get(worker) of
        undefined -> put(worker,spawn_link(fun() -> Id=monitor(process,Me), loop({Id,Me},[]) end)), ok;
        _ -> reset()
    end.
reset() -> post(empty).
loop({R,P}=Context,L) ->
    receive
        {_,empty} -> loop(Context,[]);
        {Who,{ask,V}} -> Who ! {answer,scan(L,V)}, loop(Context,L);
        {_Who,{bump,V}} -> loop(Context,refresh(L,V));
        {'DOWN',R,process,P,Why} -> exit(Why)
    end.
prefix(A) -> bounded(lists:reverse(atom_to_list(A))).
bounded([H|T]) -> if H < 68+1, H > 65-1 -> [H|bounded(T)]; true -> [] end.
unknown([H|T]) -> if H < 68+1, H > 65-1 -> [H|unknown(T)]; true -> [] end.
advance(K) -> lists:reverse(build(K,list_to_integer(K),[],0)).
build(K,Limit,A,I) ->
    Next=I+2,
    if Next > Limit -> A;
       true -> build(K,Limit,[list_to_atom(lists:concat([K,Next]))|A],Next)
    end.
entry(#{left:=L,right:=R,keep:=K}=M,X) -> V=erlang:phash2({X,L,R}), maps:put(K,V,M).
overlap(#{x:=A,y:=A}) -> erlang:phash2(A).
guarded(#{x:=X}) when X>0 -> X;
guarded(M) -> M.
select(L,P) -> [I || {I,Q,_,_} <- L, Q =:= P].
strict(L) -> [I || {I,_} <:- L].
