-module(beam_reachable_stack).
-export([keep/0, walk/1, try_value/1, entry/2]).
keep() -> fun reached/1.
reached(X) -> {ok,X}.
dropped() -> unused(42).
unused(X) -> erlang:error({absent,X}).
walk(X) -> read(element(1,X),X).
read(_,Tuple) -> element(2,Tuple).
try_value(Tuple) -> try element(2,Tuple) catch _:_ -> none end.
entry(State,Values) -> step(any,action,State,Values,first,second,last).
step(_,Tag,States,Stack,T,Ts,Extra) ->
    [_|Rest]=States,
    New=begin [A,B|Tail]=Stack, [begin [B|A] end|Tail] end,
    resume(hd(Rest),Tag,Rest,New,T,Ts,Extra).
resume(S,Tag,Rest,Stack,T,Ts,Extra) -> {S,Tag,Rest,Stack,T,Ts,Extra}.
