-module(signal_choices).
-export([run/2]).
run(V,T) ->
    Ref = monitor(process,self()),
    Child = spawn_link(fun() -> exit({Ref,V}) end),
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
finish(Ref,{Ref,V},_) -> V;
finish(_,T,missed) -> {other,T};
finish(_,_,Why) -> {other,Why}.
