-module(projected_mask).
-export([dispatch/4,open/2]).
dispatch(A,T,N,B) when is_atom(T) -> finish(A,T,N,B);
dispatch(A,T,N,B)
  when ((tuple_size(T) =:= 2 andalso ((element(1,T) bor element(2,T)) band -16) =:= 0) orelse
        (tuple_size(T) =:= 3 andalso ((element(1,T) bor element(2,T) bor element(3,T)) band -256) =:= 0))
       andalso (N band -32) =:= 0 ->
    {K,V}=closed(T,N),
    finish(A,K,V,B).
closed(T,N)
  when (tuple_size(T) =:= 2 andalso ((element(1,T) bor element(2,T)) band -16) =:= 0)
       andalso (N band -32) =:= 0 -> {short,{T,N}};
closed(T,N)
  when (tuple_size(T) =:= 3 andalso ((element(1,T) bor element(2,T) bor element(3,T)) band -256) =:= 0)
       andalso (N band -32) =:= 0 -> {long,{T,N}}.
open(T,N)
  when (tuple_size(T) =:= 2 andalso ((element(1,T) bor element(2,T)) band -16) =:= 0)
       andalso (N band -32) =:= 0 -> {short,{T,N}};
open(T,N)
  when (tuple_size(T) =:= 3 andalso ((element(1,T) bor element(2,T) bor element(3,T)) band -256) =:= 0)
       andalso (N band -32) =:= 0 -> {long,{T,N}}.
finish(A,K,V,B) -> {A,K,V,B}.
