-module(fold_inputs_probe).
-export([run/3,open/3]).
run(Op,{K,V},A) -> closed(Op,{K,V},A).
closed(go,{K,V},A) ->
    Input = [{a,{b,K},{c,V}}],
    lists:foldl(fun combine/2,A,[T || T <- lists:reverse(Input), is_tuple(T)]);
closed(stop,_,A) -> A.
open(go,{K,V},A) ->
    Input = [{a,{b,K},{c,V}}],
    lists:foldl(fun combine/2,A,[T || T <- lists:reverse(Input), is_tuple(T)]);
open(stop,_,A) -> A.
combine(T,A) -> [T|A].
