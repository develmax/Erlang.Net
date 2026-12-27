#!/usr/bin/env escript
-mode(compile).

main([Expected,Actual,Label]) ->
    {ok,Oracle}=file:read_file(Expected),
    {ok,Observed}=file:read_file(Actual),
    Rows=binary_to_term(Oracle),
    Rows=binary_to_term(Observed),
    20=length(Rows),
    Required=[{N,Path} || N<-[2,3,4,5], Path<-[opt,request,badopt,bad_request,silent]],
    Required=[{N,Path} || {N,Path,_}<-Rows],
    4=length([ok || {_,opt,{exception,error,system_limit,_}} <- Rows]),
    4=length([ok || {_,badopt,{exception,error,badarg,_}} <- Rows]),
    4=length([ok || {_,request,{reply,{error,system_limit},false,false}} <- Rows]),
    4=length([ok || {_,bad_request,{reply,{error,badopt},false,false}} <- Rows]),
    4=length([ok || {_,silent,{reply,silent,false,false}} <- Rows]),
    io:format("ok ~s exact=~B~n",[Label,length(Rows)]).
