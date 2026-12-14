-module(prepared_pairs).
-export([decorate/2, varied/2, choose/4, plain/5, chain/6, unsafe_pair/5]).
decorate(none,T) -> pack(T);
decorate(special=A,T) -> pack([{kind,A}|T]);
decorate(A,T) -> pack([{kind,A}|T]).
pack(T) -> [start|T].

varied(none,T) -> pack(T);
varied(special=A,T) -> pack([{override,A}|T]);
varied(A,T) -> pack([{kind,A}|T]).

choose(A,B,K,T) ->
    case K of
        none -> {B,decorate(A,T)};
        K -> {fixed,pack([{slot,K}|T])}
    end.

plain(A,B,T,K,H) ->
    D = proplists:get_value(depth,T,6),
    {Id,L} = choose(A,B,K,[{depth,D},{flag,false}|T]),
    R = [H|L],
    finish(Id,R).

chain(A,B,K,T,H,S) ->
    D = proplists:get_value(depth,T,6),
    {Id,L} = choose(A,B,K,[{depth,D},{flag,false}]),
    L1 = L ++ T,
    R = [H|L1],
    finish(Id,R ++ S).

unsafe_pair(A,B,T,K,H) ->
    D = proplists:get_value(depth,T,6),
    {Id,L} = partial(A,B,K,[{depth,D},{flag,false}|T]),
    R = [H|L],
    finish(Id,R).
partial(bad,_,_,_) -> wrong;
partial(A,B,K,T) -> choose(A,B,K,T).
finish(K,T) -> {K,T}.
