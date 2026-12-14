-module(guarded_inputs).
-export([relay/3, forward/1, split/3, report/3, keep/4]).
relay(A,B,P) when is_pid(P) ->
    report(P,reply,{A,B}), accepted.
split(A,B,P) when is_pid(P) ->
    report(P,reply,{A,P}), sent.
report(P,Tag,Item) -> P ! {Tag,Item}.
forward(L) when is_list(L) ->
    ?MODULE:keep({selector,x},tag,[self(),L],[]).
keep(A,B,C,D) -> {A,B,C,D}.
