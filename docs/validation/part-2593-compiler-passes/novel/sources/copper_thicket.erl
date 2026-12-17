-module(copper_thicket).
-export([probe/0, fold/1]).
fold(L) ->
    lists:foldl(fun(Op,V) -> Op(V) end, L,
                [fun(X) -> X+1 end,fun(X) -> X*3 end,
                 fun(X) -> X-2 end,fun erlang:abs/1,fun(X) -> {value,X} end]).
probe() ->
    {value,13} = fold(4),
    {value,14} = fold(-5),
    ok.
