-module(live_result).
-export([run/3,read/1,finish/3]).
run(Input,B,C) ->
    {Tag,[X]} = ?MODULE:read(Input),
    Y = ?MODULE:finish(X,B,C),
    Z = ?MODULE:finish(X,Y,C),
    ?MODULE:finish(Tag,{X,Y,Z},{B,C}).
read(Input) -> Input.
finish(A,B,C) -> {A,B,C}.
