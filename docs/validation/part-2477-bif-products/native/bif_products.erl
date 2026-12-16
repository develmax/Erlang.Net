-module(bif_products).
-export([run/2,make/0,keep/1,read/3]).
run(T,A) -> [element(1,T)|A].
make() -> fun(T,A) -> [element(2,T)|A] end.
keep(T) -> [element(1,T)|T].
read({value,K},_,S) -> {yes,get(K),S};
read(_,_,S) -> {no,missing,S}.
