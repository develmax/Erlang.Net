-module(domain_probe).
-export([value/1,head/1,public/1,empty/2,mode/3,wide/3,small/3,convert/3,alias/3,read/2]).
value(X) -> pick(X < 5).
pick(true) -> 31;
pick(false) -> 49.
public(true) -> 31;
public(false) -> 49.
head(<<V:1,_:7>>) -> choose(V,start,stop).
choose(0,A,_) -> A;
choose(1,_,B) -> B.
empty(<<>>, D) -> D;
empty(B,_) -> consume(B).
consume(B) -> {ok,B}.
mode(<<>>,first,#{key:=one}) -> a;
mode(<<>>,second,#{key:=one}) -> b;
mode(<<>>,_,_) -> a;
mode(B,_,_) -> consume(B).
wide(set,zero,_) -> <<0:34/unit:8>>;
wide(K,X,O) -> convert(K,X,O).
small(set,zero,_) -> <<0:32/unit:8>>;
small(K,X,O) -> convert(K,X,O).
convert(get,B,#{list:=yes}) when is_binary(B) -> binary_to_list(B);
convert(get,B,_) when is_binary(B) -> B;
convert(get,B,_) -> erlang:error({invalid,22,B});
convert(set,zero,_) -> <<>>;
convert(set,B,_) -> iolist_to_binary(B).
alias(set,zero,_) -> <<1>>;
alias(set=K,X,O) -> <<_,_/binary>> = convert(K,X,O);
alias(get=K,<<_,_/binary>>=X,O) -> convert(K,X,O);
alias(get,X,_) -> erlang:error({invalid,33,X}).
read(X,C) ->
    RE="(.)(.)(.)(.)(.)(.)",
    {match,[A,B,D,E,F,G]}=re:run(X,RE,[{capture,all_but_first,binary}]),
    Key=consume(A),
    {entry,Key,combine(input,B,C),combine(D,Key,C),pair(E,C),pair(F,C),pair(G,last)}.
combine(A,B,C) -> {A,B,C}.
pair(A,B) -> {A,B}.
