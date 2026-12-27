#!/usr/bin/env escript
-mode(compile).
main([Dir,Output]) ->
    {module,context_reductions}=code:load_abs(filename:join(Dir,"context_reductions")),
    Inputs=[0,1,37,1998,1999,2000,2001,3988,3992,3993,3994,3995,3996,3997,3998,3999,4000,4001,7999,8000,8001,(1 bsl 59)-1],
    Rows=[{measure,N,row(measure,N)} || N<-Inputs]++
         [{direct,B,row(direct,B)} || B<-[true,false]],
    Rows=[{Mode,Arg,context_reductions:row(Mode,Arg)} || {Mode,Arg,_}<-Rows],
    Errors=[{Name,Arg,reject(Name,Arg)} || Name<-[erlang,context_reductions],
        Arg<-[-1,[],1.0,atom,{},1 bsl 59,1 bsl 60,1 bsl 64]],
    Direct=[{Mode,Arg,entry(Mode,Arg)} || {Mode,Arg,_}<-Rows],
    ok=file:write_file(Output++".direct",term_to_binary({Direct,Errors})),
    ok=file:write_file(Output,term_to_binary({Rows,Errors})),
    io:format("~p~n",[Rows]).
row(F,X) ->
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->Parent!{self(),context_reductions:F(X)} end),
    receive
        {Pid,Row}->receive {'DOWN',Ref,process,Pid,normal}->Row after 5000->error(no_exit) end;
        {'DOWN',Ref,process,Pid,Why}->error(Why)
    after 5000-> error(timeout)
    end.
reject(Mod,X) ->
    F=case Mod of erlang->bump_reductions; context_reductions->check end,
    {Pid,Ref}=spawn_monitor(Mod,F,[X]),
    receive
        {'DOWN',Ref,process,Pid,{badarg,Stack}}->{error,badarg,Stack};
        {'DOWN',Ref,process,Pid,Why}->error({unexpected,Mod,X,Why})
    after 5000->error(timeout)
    end.

entry(F,X) ->
    {Pid,Ref}=spawn_monitor(context_reductions,F,[{report,X}]),
    receive
        {'DOWN',Ref,process,Pid,{report,Data}}->Data;
        {'DOWN',Ref,process,Pid,Why}->error(Why)
    after 5000->error(no_entry_reply)
    end.
