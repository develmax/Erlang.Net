-module(singleton_choice).
-export([pair/2,fields/2]).
pair({tag=K,N},[]) when is_integer(N) -> {K,[N]};
pair({tag=K,[N]},unwrap) -> {K,N};
pair(T,_) -> T.
fields({_,_,N,_,_}=Row,[]) when is_integer(N) -> setelement(3,Row,[N]);
fields({_,_,[N],_,_}=Row,unwrap) when is_integer(N) -> setelement(3,Row,N);
fields([_|_]=Rows,K) -> [pair(T,K) || T <- Rows];
fields(T,_) -> T.
