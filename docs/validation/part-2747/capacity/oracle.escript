#!/usr/bin/env escript
-mode(compile).
main([Dir,Output]) ->
    {module,processor_capacity}=code:load_abs(filename:join(Dir,"processor_capacity")),
    Result=processor_capacity:run(),
    N=erlang:system_info(schedulers),
    N=erlang:system_flag(schedulers_online,1),
    Result=processor_capacity:run(),
    1=erlang:system_flag(schedulers_online,N),
    Result=processor_capacity:run(),
    ok=file:write_file(Output,term_to_binary({N,Result})),
    io:format("otp ~p ~w~n",[N,Result]).
