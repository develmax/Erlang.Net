#!/usr/bin/env escript
-mode(compile).

main([Reference,Observed]) ->
    {Count,State,Expected}=validate(read(Reference)),
    {Count,State,Expected}=validate(read(Observed)),
    io:format("ok workers=~p calls=4 traces=~p~n",[Count,4*Count]).

read(Path) ->
    {ok,Bytes}=file:read_file(Path),
    binary_to_term(Bytes).

validate({N,{1,N,Opened,Read,B,A,R,C,Final}=State,Events}) ->
    [3,0,0,0,0]=Opened,[2,0,0,0,3|<<42,36,98>>]=Read,
    [{status,running},{message_queue_len,0},{messages,[]}]=Final,
    4*N=:=length(Events) orelse error({missing,N,Events}),
    Expected=case N of
        1->[[{1,0,0}],[{1,5,8}],[{1,13,13}],[{1,13,13}]];
        2->[[{1,0,0},{2,0,0}],[{1,5,8},{2,0,0}],[{1,5,8},{2,8,5}],[{1,5,8},{2,8,5}]]
    end,
    {[],Seen}=lists:foldl(fun({Summary,Rows},{Messages,Refs})->
        {Group,Rest}=lists:split(N,Messages),
        [{Ref,_,_,_}|_]=Group,
        true=is_reference(Ref),false=lists:member(Ref,Refs),
        Rows=lists:sort([{Id,I,O}||{Tag,Id,I,O}<-Group,Tag=:=Ref]),
        Input=lists:sum([I||{_,I,_}<-Rows]),
        Output=lists:sum([O||{_,_,O}<-Rows]),
        {{input,Input},{output,Output}}=Summary,
        {Rest,[Ref|Refs]}
    end,{Events,[]},lists:zip([B,A,R,C],Expected)),
    4=length(Seen),
    {N,State,Expected}.
