-module(applied_queries).
-export([query/3, finish/3, resolve/3]).
query(A,B,C) ->
    {Target,Data}=lookup(B,A),
    Target:finish(A,Data,convert(C)).
resolve(A,B,C) ->
    {Target,Data}=lookup(B,A),
    Target:finish(Data,A,convert(C)).
lookup(B,_A) -> B.
convert(C) -> {converted,C}.
finish(A,B,C) -> {A,B,C}.
