-module(checked_values).
-export([run/2,project/2,spill/2,retain/2]).
run(P,Q) ->
    A = {P,Q},
    check(P,Q,A),
    {ok,X} = read(Q),
    [H,_|_] = parts(X),
    finish(P,H).
project(R,B) ->
    {tag,A} = R,
    observe(R,B,A),
    take(A),
    [X,_|_] = parts(B),
    finish(B,X).
check(P,Q,{P,Q}) -> ok.
observe({tag,A},_,A) -> ok.
take(A) -> {used,A}.
read({yes,X}) -> {ok,X};
read(Other) -> Other.
parts(X) -> X.
finish(A,B) -> {A,B}.
pack(X) -> {ok,[X]}.
spill(A,B) ->
    {ok,[R]} = pack(B),
    finish(parts(R),parts([A])).
both(L,A) -> {L,A}.
retain(A,B) ->
    {ok,[R]} = pack(B),
    finish(parts(R),both([A],A)).
