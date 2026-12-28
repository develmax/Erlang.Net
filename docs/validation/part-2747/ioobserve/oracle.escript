#!/usr/bin/env escript
-mode(compile).

main([Dir,File]) ->
    {module,io_trace_protocol}=code:load_abs(filename:join(Dir,"io_trace_protocol")),
    {ok,Installed}=erl_ddll:loaded_drivers(),
    true=lists:member("ram_file_drv",Installed),
    N=erlang:system_info(schedulers),
    Parent=self(),
    {Pid,Monitor}=spawn_monitor(fun()->
        Parent ! {self(),io_trace_protocol:run(Parent)},
        receive stop->ok after 10000->error(timeout) end
    end),
    Value=receive
        {Pid,Result} -> Result;
        {'DOWN',Monitor,process,Pid,Why}->error(Why)
    after 10000->error(statistics_timeout)
    end,
    Ref=erlang:trace_delivered(Pid),
    receive {trace_delivered,Pid,Ref}->ok after 10000->error(barrier) end,
    Traces=collect(Pid,[]),
    Pid!stop,
    receive {'DOWN',Monitor,process,Pid,normal}->ok after 5000->error(failed) end,
    io:format("~p~n",[{N,Value,Traces}]),
    ok=file:write_file(File,term_to_binary({N,Value,Traces})).

collect(Pid,Acc) ->
    receive
        {trace,Pid,'receive',Message}->collect(Pid,[Message|Acc])
    after 0->lists:reverse(Acc)
    end.
