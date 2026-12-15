-module(projected_dispatch).
-export([handle/3,warn/2]).
handle({job,T,K,V,Limit,Time},From,{state,_,_,D}=S) ->
    R=read(K,D),
    queue(size_of(R)=<Limit,R,{T,From},K,V,Time,S);
handle(Req,From,S) ->
    {response,route(Req,From,S),S}.
route({check,K},_,{state,_,_,D}) -> size_of(read(K,D));
route(copy,_,S) -> S;
route(length,_,{state,X,_,_}) -> lists:reverse(X);
route({get,K},_,{state,_,_,D}) -> payload(read(K,D));
route(index,_,{state,_,N,_}) -> N;
route(keys,_,{state,_,_,D}) -> all(D);
route(Req,From,_) ->
    ?MODULE:warn(unhandled,{event,request,[Req,From]}),
    rejected.
queue(A,B,C,D,E,F,G) -> {A,B,C,D,E,F,G}.
read(K,D) -> maps:get(K,D,[]).
size_of(R) -> length(R).
payload(R) -> {found,R}.
all(D) -> maps:keys(D).
warn(A,B) -> put(warning,{A,B}).
