-module(callback_roots).
-export([run/1]).

run({Op, N}) ->
    Xs = lists:seq(1, N),
    Shared = {tag, lists:seq(1, 20)},
    F = fun(I) ->
        true = erlang:garbage_collect(),
        {I, [I | Xs], Shared}
    end,
    Ys = case Op of
        map -> lists:map(F, Xs);
        filtermap -> lists:filtermap(fun(I) -> {true, F(I)} end, Xs);
        foldl -> lists:foldl(fun(I, A) -> [F(I) | A] end, [], Xs);
        nested -> lists:map(fun(I) -> lists:map(F, [I, I+1]) end, Xs)
    end,
    true = erlang:garbage_collect(),
    {Op, Ys, Shared}.
