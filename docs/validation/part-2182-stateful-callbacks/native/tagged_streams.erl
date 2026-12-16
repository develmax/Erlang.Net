-module(tagged_streams).
-export([read/2, write/3, build/3, protect/1]).
read({left,A},K) -> left(A,K);
read({right,A},K) -> right(A,K);
read(A,_) -> error({bad_key,{source,A}}).

write({left,A},item,{ref,B}) when is_reference(B) -> left(A,B);
write({left,A},item,B) -> right(A,B);
write({left,A},other,B) -> pair(A,B);
write({right,A},item,{token,B}) when is_integer(B) -> right(A,B);
write({right,A},item,B) -> left(A,B);
write({left,A},K,V) -> triple(A,K,V);
write({right,A},K,V) -> reverse_triple(A,K,V);
write(A,_,_) -> error({bad_key,{source,A}}).

left(A,B) -> {left,A,B}.
right(A,B) -> {right,A,B}.
pair(A,B) -> {A,B}.
triple(A,B,C) -> {A,B,C}.
reverse_triple(A,B,C) -> {C,B,A}.

build(red,D,#{tone := T}) -> {ok,{red,pair(D,T)}};
build(red,D,M=#{}) -> build(red,D,M#{tone => 7});
build(blue,D,#{}) -> {ok,{blue,step(D)}}.

protect(X) ->
    try step(X)
    catch error:{fault,R} -> {failed,R}
    end.

step({fail,R}) -> error(R);
step({toss,R}) -> throw(R);
step(X) -> X.
