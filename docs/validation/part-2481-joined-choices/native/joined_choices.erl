-module(joined_choices).
-export([run/2,live/2]).
run(K,V) ->
    Ref = setup(K,V),
    Result = case read_ref(Ref) of
                 11 -> accepted;
                 _ -> rejected
             end,
    finish(Ref),
    Result.
live(K,V) ->
    Ref = setup(K,V),
    Result = case read_ref(Ref) of 11 -> accepted; _ -> rejected end,
    put(Result,Ref),
    Result.
setup(K,V) -> put(K,V),K.
read_ref(Ref) -> get(Ref).
finish(Ref) -> erase(Ref).
