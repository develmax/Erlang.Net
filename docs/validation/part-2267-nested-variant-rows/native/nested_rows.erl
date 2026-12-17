-module(nested_rows).
-export([take/1,peek/1,inspect/1]).
-record(data,{a,b,c,d,e}).
take(V) -> pop(#data{d=V}).
pop(S) ->
    case first(S#data.d) of
        {none,_} -> S;
        {{found,{A,B,C}},Next} -> finish(A,B,C,S#data{d=Next})
    end.
finish(A,B,C,S) -> {A,B,C,S}.
peek(S) ->
    {_,Next} = first(S#data.d),
    case first(Next) of
        {{found,{A,B}},_} -> effect(A,B);
        {none,_} -> ok
    end,
    S#data{d=Next}.
effect(A,B) -> put(A,B).
inspect({{found,{A,A}},_}) -> A;
inspect(_) -> other.
first(V) -> hd(V).
