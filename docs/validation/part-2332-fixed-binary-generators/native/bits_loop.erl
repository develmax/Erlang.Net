-module(bits_loop).
-export([run/1,convert/2,escape/2]).
run(D) when is_binary(D) -> blocks(D).
blocks(D) ->
    <<Chunk:(bit_size(D) div 16)/binary-unit:16, Tail/binary>> = D,
    Out = << <<(element(A,{7,8,9})):8,(element(B,{7,8,9})):8>> || <<A,B>> <= Chunk >>,
    finish(Tail, Out).
finish(<<A,R/binary>>, Acc) ->
    finish(R, <<Acc/binary,(element(A,{7,8,9})):8>>);
finish(<<>>, Acc) -> Acc.
convert(D,a) when is_binary(D) -> pairs(D,1);
convert(D,b) when is_binary(D) -> pairs(D,3).
pairs(D,K) ->
    <<Chunk:(byte_size(D) div 2)/binary-unit:16, Tail/binary>> = D,
    Out = << <<(element(A+K,{2,3,4,5})):16,(element(B+K,{2,3,4,5})):16>> || <<A,B>> <= Chunk >>,
    rest(Tail,K,Out).
rest(<<A,R/binary>>,K,Acc) ->
    rest(R,K,<<Acc/binary,(element(A+K,{2,3,4,5})):16>>);
rest(<<>>,_,Acc) -> Acc.
escape(<<A,R/binary>>, Acc) ->
    escape(R, <<Acc/binary,(element(A,{7,8,9})):8>>);
escape(<<>>, Acc) -> Acc.
