-module(protected_keys).
-export([lookup/1,retire/2,verify/2]).
lookup(Key) ->
    try ets:lookup(local_keys, Key) of
        [{Key,V}] -> V;
        [] -> missing
    catch _:_ -> missing end.
retire(Key,Expected) ->
    case try ets:lookup(local_keys, Key) of
             [{Key,V}] -> V;
             [] -> missing
         catch _:_ -> missing end of
        missing -> ok;
        Expected ->
            true = ets:delete(local_keys, Key),
            true = ets:delete(local_keys, Expected)
    end,
    erase(Expected).
verify(Key,Expected) ->
    case try ets:lookup(local_keys, Key) of
             [{Key,Expected}] -> Expected;
             [] -> missing
         catch _:_ -> missing end of
        missing -> ok;
        Expected ->
            true = ets:delete(local_keys, Key),
            true = ets:delete(local_keys, Expected)
    end,
    erase(Expected).
