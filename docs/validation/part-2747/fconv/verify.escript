#!/usr/bin/env escript
-mode(compile).
main([Oracle,Actual,Label]) ->
    Rows=read(Oracle),
    565=length(Rows),
    32=length([error || {_,_,{error,badarith,[_|_]}}<-Rows]),
    533=length([ok || {_,_,{return,Value}}<-Rows,is_float(Value)]),
    Rows=read(Actual),
    io:format("ok ~s exact=565~n",[Label]).
read(Path) ->
    {ok,Bytes}=file:read_file(Path),
    binary_to_term(Bytes).
