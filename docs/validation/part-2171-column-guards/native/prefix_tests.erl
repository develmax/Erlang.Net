-module(prefix_tests).
-export([lookup/1, flags/2, check/1]).
-record(job,{pair,one=none,two=none}).
lookup(T) ->
    case T of
        {key,_, "go"} -> next;
        {key,_, "goto"} -> next;
        {key,_, "hx"} -> stop;
        {key,_, "halt"} -> stop;
        {key,_, "hy"} -> wait;
        {key,L,S} -> fail(L,{wrong,S})
    end.
flags({K,{_,_,Text}},V) ->
    R = #job{pair={K,V}},
    case Text of
        [97,98|_] -> R#job{one=set};
        [99,100,97,98|_] -> R#job{one=set,two=set};
        [99,100|_] -> R#job{two=set};
        _ -> R
    end.
check(#job{one=A,two=B}=R) when A =/= none andalso B =/= none -> R;
check(R) -> fail(0,{missing,R}).
fail(L,What) -> {L,What}.
