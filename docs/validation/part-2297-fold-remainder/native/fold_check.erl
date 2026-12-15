-module(fold_check).
-export([consume/2, collect/2]).
collect(Items,Keys) ->
    {_,Pairs}=take(Keys,[],[]),
    checked(Items,Pairs).
take([K|Ks],M,A) -> take(Ks,M,[{K,used}|A]);
take([],M,A) -> {M,A}.
checked(Items,[]) -> Items;
checked(Items,Keys) ->
    {Done,Left}=lists:mapfoldl(fun remove/2, maps:from_list(Keys), Items),
    0 = map_size(Left),
    Done.
consume(Items,[]) -> Items;
consume(Items,Keys) ->
    {Done,Left}=lists:mapfoldl(fun remove/2, maps:from_list(Keys), Items),
    0 = map_size(Left),
    Done.
remove(K,M) -> {K,maps:remove(K,M)}.
