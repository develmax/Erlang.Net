-module(counted_visits).
-export([run/1]).
run(L) -> visit(L,self(),0).
visit([Me|T],Me,N) -> visit(T,Me,N);
visit([P|T],Me,N) ->
    case query(P,owner) of
        {owner,Me} ->
            notify(P,valid),
            visit(T,Me,N+1);
        _ -> visit(T,Me,N)
    end;
visit([],_,0) -> none;
visit([],_,_) -> complete().
complete() -> done.
query(P,_) -> P.
notify(P,T) -> self() ! {T,P}.
