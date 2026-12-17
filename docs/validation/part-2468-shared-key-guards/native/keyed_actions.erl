-module(keyed_actions).
-export([run/3, fold/2, step/2]).
run(K,V,Xs) ->
    case lists:keysearch(K,1,Xs) of
        false -> Xs ++ [{K,V}];
        {value,{_,Old}} when Old =:= V -> Xs;
        {value,{_,_}} -> lists:keyreplace(K,1,Xs,{K,V})
    end.
fold(Values,Initial) ->
    Action = fun({Key,Value},Acc) when Key /= skip -> run(Key,Value,Acc);
                (Value,Acc) when Value /= reserved, Value /= unsupported -> Acc ++ [Value];
                (Value,_) -> exit({invalid,{item,[Value]}})
             end,
    lists:foldl(Action,Initial,Values).
step({Key,Value},Acc) when Key /= skip -> run(Key,Value,Acc);
step(Value,Acc) when Value /= reserved, Value /= unsupported -> Acc ++ [Value];
step(Value,_) -> exit({invalid,{item,[Value]}}).
