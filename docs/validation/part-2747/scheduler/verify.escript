#!/usr/bin/env escript
-mode(compile).
main([Oracle,Actual,Label]) ->
    {API,Rows,_}=read(Oracle),
    6=length(API),
    79=length(Rows),
    34=length([error || {_Args,{error,_Reason,[_|_]}}<-Rows]),
    Rows=read(Actual),
    io:format("ok ~s exact=79~n",[Label]).
read(Path) ->
    {ok,Bytes}=file:read_file(Path),
    binary_to_term(Bytes).
