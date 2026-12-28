#!/usr/bin/env escript
-mode(compile).

main(["code",Image,_]) ->
    {beam_file,proc_budget,_,_,_,Fns}=beam_disasm:file(Image),
    [{allocate,0,1}]=[I||{function,wake,_,_,Code}<-Fns,I={allocate,_,_}<-Code],
    io:format("ok worker allocate=0~n");
main([Expected,Actual,Label,_]) ->
    {ok,E}=file:read_file(Expected),
    {ok,A}=file:read_file(Actual),
    Rows=binary_to_term(E),
    Rows=binary_to_term(A),
    40=length(Rows),
    40=length(lists:usort([K||{K,_}<-Rows])),
    [ok=check(Row)||Row<-Rows],
    io:format("ok ~s exact=40~n",[Label]).

check({{erlang,_},{{7,7},normal,{0,0},{0,0}}}) -> ok;
check({{proc_lib,N},{{13,13},killed,{0,0},{0,0}}}) when N>0,N<253 -> ok;
check({{proc_lib,N},{{13,13},normal,{0,0},{1,6}}}) when N=:=0;N>=253 -> ok.
