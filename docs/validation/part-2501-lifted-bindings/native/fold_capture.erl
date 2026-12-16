-module(fold_capture).
-export([run/3,keep/3,plain/3]).
run(Items,Seed,Env) ->
    lists:foldl(fun(Key,Map) -> maps:put(Key, pair(Env,Key), Map) end,Seed,Items).
keep(Items,Seed,Env) ->
    lists:foldl(fun(Key,Map) -> maps:put(pair(Env,Key), Key, Map) end,Seed,Items).
plain(Key,Map,Env) -> maps:put(Key, pair(Env,Key), Map).
pair(Env,Key) -> {Env,Key}.
