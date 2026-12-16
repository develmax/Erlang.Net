-module(list_fields).
-export([first/1,second/1,retain/1,open/1]).
-record(pair,{left,right}).
first(T) ->
    case unwrap(T) of
        {tag,_,[L,_]} -> L;
        V -> (data(V))#pair.left
    end.
second(T) ->
    case unwrap(T) of
        {tag,_,[_,R]} -> R;
        V -> (data(V))#pair.right
    end.
retain(T) ->
    case unwrap(T) of
        {tag,_,[H,H] = L} -> {H,L};
        V -> V
    end.
open(T) ->
    case unwrap(T) of
        {tag,_,[H|R]} -> {H,R};
        V -> V
    end.
unwrap({wrapper,X}) -> X;
unwrap(X) -> X.
data({tag,_,_}) -> #pair{left=fallback,right=other};
data(X) -> X.
