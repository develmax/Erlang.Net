-module(typed_mail).
-record(s,{watch,items=[],count=0}).
-export([run/2]).
run(P,W) -> loop(P,#s{watch=W}).
loop(P,S) ->
    receive
        M when element(1,M) =:= relay ->
            _ = report(M,S),
            loop(P,S);
        {gone,P,R} -> stop(R,S);
        {gone,C,R} when S#s.watch =:= C ->
            stop(R,S#s{watch=none});
        {gone,_,late} -> stop(closed,S);
        {gone,I,_} ->
            L = lists:delete(I,S#s.items),
            N = S#s.count - 1,
            loop(P,S#s{items=L,count=N});
        {ask,F} ->
            F ! {reply,ok},
            loop(P,S);
        Any ->
            Next = update(Any,S),
            loop(P,Next)
    end.
report({relay,F},S) -> F ! S.
update(_,S) -> S.
stop(R,S) -> {R,S}.
