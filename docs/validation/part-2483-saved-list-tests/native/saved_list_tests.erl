-module(saved_list_tests).
-export([run/2,changed/2]).
-record(item,{id}).
run(L,K) ->
    put(K,started),
    Items = [I || I <- L,is_record(I,item)],
    case Items of
        [] -> none;
        _ -> put(K,used), finish(Items,K)
    end.
changed(L,K) ->
    Items = [I || I <- L,is_record(I,item)],
    put(K,used),
    case Items of [] -> none; _ -> finish(Items,K) end.
finish(Is,K) -> {K,Is}.
