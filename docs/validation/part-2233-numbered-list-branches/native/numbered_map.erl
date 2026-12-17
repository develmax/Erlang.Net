-module(numbered_map).
-export([run/3,open/3]).
run(A,B,L) when is_list(L) -> walk(A,B,L,2,[]).
walk(A,B,[H],I,S) ->
    R=combine(A,B,H,I,last),
    {ready,lists:reverse([{I,R}|S])};
walk(A,B,[H|T],I,S) ->
    R=combine(A,B,H,I,more),
    walk(A,B,T,I+2,[{I,R}|S]).
open(A,B,L) -> step(A,B,L,0,[]).
step(A,B,[H],I,S) ->
    R=combine(A,B,H,I,last),
    {ready,lists:reverse([{I,R}|S])};
step(A,B,[H|T],I,S) ->
    R=combine(A,B,H,I,more),
    step(A,B,T,I+2,[{I,R}|S]).
combine(A,B,H,I,F) -> {A,B,H,I,F}.
