-module(harbor_ridge).
-export([probe/0, read/2, step/1]).
read(Left, Right) ->
    N = case Left of
            {start,A} when is_integer(A), A > 0 -> A;
            {stop,B} when is_binary(B) -> byte_size(B);
            unknown -> 11;
            _ -> 0
        end,
    try ?MODULE:step(Right) of
        {value,C} -> {N,C};
        ignore -> N
    catch
        error:offline -> {fallback,N}
    end.
step(offline) -> erlang:error(offline);
step(X) -> X.
probe() ->
    {4,5} = read({start,4},{value,5}),
    2 = read({stop,<<"vw">>},ignore),
    {fallback,11} = read(unknown,offline),
    0 = read({start,-1},ignore),
    ok.
