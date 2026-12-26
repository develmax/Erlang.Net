#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    [sample(L,K) || L <- [465,466,467,477,478], K <- [true,false]],
    [minor(L,K) || L <- [605,606,607,698,699], K <- [true,false]].
sample(L,K) ->
    {P,R}=spawn_opt(fun() ->
        V=lists:seq(1,10),
        put(hold,{V,V}),
        true=erlang:garbage_collect(),
        {A,B}=get(hold),
        true=erts_debug:same(A,B)
    end,[monitor,{max_heap_size,#{size=>L,kill=>K,error_logger=>false}}]),
    receive {'DOWN',R,process,P,Reason}->io:format("~w ~w ~w~n",[L,K,Reason])
    after 5000 -> error(timeout) end.

minor(L,K) ->
    Parent=self(),
    {P,R}=spawn_opt(fun() ->
        V=lists:seq(1,67),
        put(hold,{V,V}),
        Parent!ready,
        receive go -> {A,B}=get(hold),true=erts_debug:same(A,B) end
    end,[monitor,{max_heap_size,#{size=>L,kill=>K,error_logger=>false}}]),
    receive ready ->
        erlang:garbage_collect(P),
        erlang:garbage_collect(P,[{type,minor}]),
        P!go
    after 3000 ->error(ready) end,
    receive {'DOWN',R,process,P,Reason}->io:format("minor ~w ~w ~w~n",[L,K,Reason])
    after 5000 -> error(timeout) end.
