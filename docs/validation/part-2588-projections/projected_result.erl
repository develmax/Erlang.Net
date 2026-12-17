-module(projected_result).
-export([run/3,read/1,finish/3]).
run(Input,B,C) ->
    {Tag,[X]} = ?MODULE:read(Input),
    ?MODULE:finish(Tag,X,{B,C}).
read(Input) -> Input.
finish(A,B,C) -> {A,B,C}.
