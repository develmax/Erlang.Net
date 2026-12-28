#!/usr/bin/env escript
-mode(compile).
main([Reference,Actual,Mode]) ->
    {_,Expected}=read(Reference),
    {Configured,Online,Available,Quota}=Expected,
    lists:foreach(fun
        (unknown)->ok;
        (N) when is_integer(N),N>0->ok
    end,[Configured,Online,Available,Quota]),
    [Expected,Expected,Expected]=read(Actual),
    io:format("ok ~s selectors=4 samples=3~n",[Mode]).
read(Path) ->
    {ok,Bytes}=file:read_file(Path),
    binary_to_term(Bytes).
