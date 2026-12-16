-module(series_steps).
-export([validated/5, change/3, run/1, probe/1, unchecked/2, consume/2]).
-record(config,{op,n,m}).

validated(S,A,B,C,D) -> combine(S,check(A),fixed(B),check(C),check(D)).
check(X) -> put(trail,[X|get(trail)]), X.
fixed(tag) -> 7;
fixed(_) -> erlang:error(wrong).
combine(S,A,B,C,D) -> {S,A,B,C,D}.

change(S,A,B) ->
    X = check(A),
    Y = check(B),
    Prior = snapshot(S,<<>>,start),
    case replace(S,X,Y) of
        done -> commit(S,old,Prior), done;
        Else -> Else
    end.
snapshot(S,_,_) -> get(S).
replace(S,X,Y) -> put(S,{X,Y}), get(mode).
commit(S,K,V) -> done = store(S,K,V).
store(S,K,V) -> put({S,K},V), get(ack).

run(S) -> loop(S,config(),[]).
probe(S) -> invoke(S,second()).
config() -> #config{op=fun first/3,n=3 bsl 1,m=2}.
second() -> #config{op=fun last/3,n=6,m=4}.
first(S,N,K) -> [V|T] = get(S), put(S,T), put(limits,{N,K}), V.
last(S,N,K) -> {S,N,K}.
loop(S,C,Acc) ->
    case invoke(S,C) of
        {wait,_,_}=Info -> Info;
        {more,V} -> loop(S,C,pair(Acc,V));
        {done,V} -> pair(Acc,V)
    end.
pair(A,B) -> {A,B}.
invoke(S,C) ->
    F = C#config.op,
    N = C#config.n,
    M = C#config.m,
    F(S,N,M).
unchecked(S,C) ->
    F = C#config.op,
    N = C#config.n,
    M = C#config.m,
    F(S,N,M).

consume(S,{blocked,Why,Data}) ->
    Old = previous(S,part),
    store(S,part,pair(Old,Data)),
    erlang:error({blocked,Why});
consume(S,Data) when is_list(Data); is_binary(Data) ->
    Old = previous(S,part),
    pair(Old,Data).
previous(S,K) -> get({S,K}).
