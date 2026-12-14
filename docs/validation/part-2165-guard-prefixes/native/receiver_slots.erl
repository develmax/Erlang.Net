-module(receiver_slots).
-export([build/1]).
-record(state,{original,root,child}).
build(Config) ->
    Tag = proplists:get_value(name, Config),
    Root = lists:duplicate(2,Tag),
    Child = lists:duplicate(3,Tag),
    A = lists:duplicate(2,proplists:get_value(key,Config)),
    B = lists:duplicate(1,Tag),
    lists:append(B,A),
    lists:append(Child,B),
    {Root,#state{original=Config,root=Root,child=Child}}.
