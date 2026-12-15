-module(depth_walk).
-export([walk/2]).
-record(link,{meta,target,info}).
-record(value,{meta,term}).
walk(Kind,Nodes) -> descend(Nodes,[],Kind,6).
descend(_,_,_,0) -> rejected;
descend([#link{target=X}|T],A,K,N) -> descend([X|T],A,K,N-1);
descend([#value{term=X}|T],A,K,N) -> descend(T,[[entry,X]|A],K,N-1);
descend([H|T],A,K,N) ->
    case is_node(H) of
        true ->
            case descend(children(H),[],kind(H),N-1) of
                {done,Key} -> descend(T,[Key|A],K,N-1);
                rejected -> rejected
            end;
        false -> rejected
    end;
descend([],A,K,_) -> {done,[K|A]}.
is_node({node,_,_}) -> true;
is_node(_) -> false.
children({node,_,C}) -> C.
kind({node,K,_}) -> K.
