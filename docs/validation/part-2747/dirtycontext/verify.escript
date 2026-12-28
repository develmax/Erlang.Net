#!/usr/bin/env escript
-mode(compile).
main([Reference,Actual,Mode]) ->
    Rows=read(Reference),
    Guest=read(Actual),
    64=length(Rows),64=length(Guest),
    Expected=[{0,2,2,2,2}||_<-Rows],
    Deltas=deltas(Rows),Deltas=deltas(Guest),
    Expected=Deltas,
    io:format("ok ~s samples=64 normal=0 dirty=2~n",[Mode]).

read(Path)->
    {ok,Bytes}=file:read_file(Path),
    binary_to_term(Bytes).

deltas(Rows) ->
    [begin
        {P0,P1,P2,P3,P4,P5}=Row,
        true=lists:all(fun(N)->is_integer(N) andalso N>0 end,tuple_to_list(Row)),
        {P1-P0,P2-P1,P3-P2,P4-P3,P5-P4}
    end||Row<-Rows].
