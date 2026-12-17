-module(tagged_outputs).
-export([box/2,low/2,high/2,open/3,inspect/1,emit/2]).
box({a,_},Details) -> {ok,Details};
box({c,R},_) -> {failed,{item,{other,R}}};
box({b,R},_) -> {failed,{item,{b,R}}}.
low(N,K) -> check(N,K,low).
high(N,K) -> check(N,K,high).
check(N,K,low) when K =< N -> ok;
check(N,K,high) when N =< K -> ok;
check(_,_,_) -> {error,range}.
open(N,K,low) when K =< N -> ok;
open(N,K,high) when N =< K -> ok;
open(_,_,_) -> {error,range}.
-record(whole,{a,b}).
-record(meta,{a,b,c}).
-record(part,{v}).
inspect(X) -> encode(make(X)).
make({#whole{}=T,skip}) -> T;
make({A,B}) -> {A,B}.
encode(Key=#whole{}) -> tagged_outputs:emit(main,Key);
encode({I,#meta{}}) when is_integer(I) -> tagged_outputs:emit(int,I);
encode({#part{v=V},_}) -> V.
emit(K,V) -> {K,V}.
