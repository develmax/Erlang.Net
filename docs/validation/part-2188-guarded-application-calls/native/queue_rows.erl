-module(queue_rows).
-export([run/2, stage/2]).
run(M,K) -> cycle(maps:to_list(M),[],[],[],K).

cycle([],Q,_Seen,Out,_K) -> finish(Q,Out,false);
cycle(L,Q,S,O,K) ->
    {More,Queue} = drain(L,Q,[],S,K),
    case inspect(Queue,O) of
        {ready,V,New,Acc} -> cycle(More,New,[V],Acc,K);
        {rejected,R,New} -> finish(New,O,R)
    end.

drain([{V,Needs}|T],Q,A,S,K) ->
    case Needs -- S of
        [] ->
            Id = request(V,K),
            Next = store_id(Id,V,Q),
            drain(T,Next,A,S,K);
        Rest ->
            Updated = [{V,Rest}|A],
            drain(T,Q,Updated,S,K)
    end;
drain([],Q,A,_S,_K) -> {A,Q}.

request(V,K) -> {V,K}.
store_id(Id,V,Q) -> [{V,Id}|Q].
inspect([],_) -> exit(stalled);
inspect([{V,{V,pass}}|Q],O) -> {ready,V,Q,[V|O]};
inspect([{V,_}|Q],_) -> {rejected,{failed,V},Q}.
finish(Q,O,R) -> {Q,O,R}.

stage(A,Mode) ->
    case initial(A) of
        proceed when Mode =/= [] ->
            K = project(A),
            case attempt(K,Mode) of
                completed -> completed;
                {failed,R} ->
                    compensate(K),
                    {failed,R}
            end;
        Else -> Else
    end.
initial(skip) -> skipped;
initial(_) -> proceed.
project(fail) -> error(projection);
project(A) -> {key,A}.
attempt(_,pass) -> completed;
attempt(_,reject) -> {failed,detail};
attempt(_,invalid) -> {alien,detail};
attempt(_,bad) -> broken.
compensate({key,crash}) -> error(cleanup);
compensate(_) -> ignored.
