-module(transfer_rows).
-export([notify/2]).
-record(data,{a,b,c,d,e}).
notify(Key,S) ->
    case first(Key,S#data.a) of
        {found,Who} ->
            Who ! {sent,Key},
            pop(S#data{a=change(Key,S#data.a)});
        none -> S
    end.
first(_,V) -> V.
change(K,_) -> K.
pop(S) ->
    case first(S#data.d) of
        {none,_} -> S;
        {{found,{A,B,C}},Next} -> finish(A,B,C,S#data{d=Next})
    end.
finish(A,B,C,S) -> {A,B,C,S}.
first(V) -> hd(V).
