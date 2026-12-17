-module(scan_choices).
-record(box,{data,name}).
-export([matches/2,scan/7,prepare/2,wrap/2,check/1,finish/4]).
matches({by_name,N},#box{name=V}) ->
    scan_choices:prepare(name,N)==project(V);
matches({by_key,K},#box{name=V}) ->
    equals(K,scan_choices:wrap(key,convert(V))).
project(V) -> term_to_binary(V).
convert(V) -> term_to_binary(V).
equals(A,B) -> scan_choices:prepare(equal,{A,B}).
prepare(name,N) -> term_to_binary(N);
prepare(equal,{A,B}) -> A == B.
wrap(key,V) -> V.
scan(_,_,_,[],_,_,_) -> {error,not_found};
scan(A,B,C,[H|T],D,E,F) ->
    maybe
        true ?= matches(D,H),
        true ?= allowed(H,E,F),
        ok ?= finish_one(A,C,B,H)
    else
        _ -> scan(A,B,C,T,D,E,F)
    end.
allowed(#box{data=Data},_,_) ->
    case scan_choices:check(Data) of
        yes -> true;
        _ -> denied
    end.
check(V) -> V.
finish_one(A,C,B,H) ->
    case scan_choices:finish(A,C,B,H) of
        true -> ok;
        false -> {error,no}
    end.
finish(A,C,B,H) -> self() ! {A,C,B,H}, A==accept.
