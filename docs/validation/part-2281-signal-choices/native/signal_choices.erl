-module(signal_choices).
-export([run/3]).
run(F,T,S) ->
    Ref = monitor(process,self()),
    Child = spawn_link(fun() ->
        calendar:local_time(),
        put(flag,S),
        exit({Ref,F()})
    end),
    await(Child, Ref, T, missed).
await(P,R,T,Why) ->
    receive
        {'EXIT',P,Reply} ->
            infinity == T orelse demonitor(R,[flush]),
            finish(R,Reply,Why);
        {'DOWN',R,process,_,_} ->
            abandon(P,R,closed)
    after T ->
        demonitor(R,[flush]),
        abandon(P,R,late)
    end.
abandon(P,R,Why) ->
    exit(P,kill),
    await(P,R,infinity,Why).
finish(Ref,{Ref,V},_Unused) -> V;
finish(_,T,missed) -> {other,T};
finish(_,_,Why) -> {other,Why}.
