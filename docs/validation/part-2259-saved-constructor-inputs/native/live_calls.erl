-module(live_calls).
-export([send/1,fold/2,short/0,safe/0,guarded/2,unsafe/1]).
send(Value) ->
    deliver([node()|nodes()],key,Value),
    ok.
deliver(List,Tag,Value) ->
    self() ! {Tag,List,Value}.
fold(A,B) ->
    combine(A,B,[self()|nodes()],limit).
combine(A,B,C,D) -> {A,B,C,D}.
short() ->
    erlang:hd([node()|nodes()]).
safe() ->
    consume({self(),registered()}).
consume({Pid,Names}) -> {Pid,is_list(Names)}.
guarded(X, Flag) ->
    case Flag of
        true -> deliver([node()|nodes()],ready,X);
        false -> X
    end.
unsafe(X) ->
    lists:nth(X, [node()|nodes()]).
