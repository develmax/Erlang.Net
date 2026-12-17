-module(send_continuations).
-export([query/0,notify/2,nested/3,match/1]).
query() ->
    group_leader() ! {lookup,self()},
    receive {result,Value} -> Value after 200 -> expired end.
notify(To,State) ->
    To ! {self(),tick},
    step(To,State).
nested(To,State,Tag) ->
    To ! {Tag,self(),State},
    follow(Tag,State,To).
step(To,S) -> {To,S}.
follow(Tag,S,To) -> {To,S,Tag}.
match(Expected) ->
    group_leader() ! {lookup,self()},
    receive {result,Expected} -> Expected after 0 -> expired end.
