-module(context_reductions).
-export([measure/1, direct/1, check/1,row/2]).

measure(Input) ->
    N=case Input of {report,X}->X; X->X end,
    {reductions,P0}=erlang:process_info(self(),reductions),
    true=erlang:bump_reductions(N),
    {reductions,P1}=erlang:process_info(self(),reductions),
    false=erlang:process_flag(sensitive,true),
    {reductions,P2}=erlang:process_info(self(),reductions),
    true=erlang:process_flag(sensitive,true),
    {reductions,P3}=erlang:process_info(self(),reductions),
    true=erlang:process_flag(sensitive,false),
    {reductions,P4}=erlang:process_info(self(),reductions),
    true=erlang:bump_reductions(4000),
    {reductions,P5}=erlang:process_info(self(),reductions),
    true=erlang:bump_reductions(4001),
    {reductions,P6}=erlang:process_info(self(),reductions),
    Result={P0,P1,P2,P3,P4,P5,P6},
    case Input of {report,_}->exit({report,Result}); _->Result end.

direct(Input) ->
    Value=case Input of {report,X}->X; X->X end,
    {reductions,P0}=erlang:process_info(self(),reductions),
    false=erlang:process_flag(sensitive,Value),
    {reductions,P1}=erlang:process_info(self(),reductions),
    Value=erlang:process_flag(sensitive,false),
    {reductions,P2}=erlang:process_info(self(),reductions),
    Result={P0,P1,P2},
    case Input of {report,_}->exit({report,Result}); _->Result end.

check(N) -> {ok,erlang:bump_reductions(N)}.

row(F,X) ->
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->Parent!{self(),context_reductions:F(X)} end),
    receive
        {Pid,Row}->receive {'DOWN',Ref,process,Pid,normal}->Row after 5000->error(no_exit) end;
        {'DOWN',Ref,process,Pid,Why}->error(Why)
    after 5000-> error(timeout)
    end.
