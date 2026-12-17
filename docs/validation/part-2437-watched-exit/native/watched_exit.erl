-module(watched_exit).
-export([run/4,finish/1]).
run(P,C,M,S) ->
    receive
        {P,get,R} ->
            P ! {answer,R,C,M},
            run(P,C,M,S);
        {P,done} ->
            Next = before(M,S),
            exit(C,shutdown),
            receive {gone,C,_} -> ok end,
            catch M:finish(Next),
            exit(normal);
        {gone,P,Why} ->
            Next = before(M,S),
            exit(C,Why),
            receive {gone,C,_} -> ok end,
            catch M:finish(Next),
            exit(Why);
        {gone,C,Why} ->
            Next = before(M,S),
            catch M:finish(Next),
            exit(Why);
        _ -> run(P,C,M,S)
    end.
before(_,S) -> {ready,S}.
finish(X) -> self() ! X, exit(ignored).
