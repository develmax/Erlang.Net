#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Input,Output]) ->
    {ok,Bytes} = file:read_file(Input),
    Parent = self(),
    Filter = fun(#{msg := {report,#{label := {proc_lib,crash},report := [Own,_]}}},_) ->
                     Parent ! {report,proplists:get_value(pid,Own),Own}, stop;
                (_,_) -> ignore
             end,
    ok = logger:add_primary_filter(audit,{Filter,none}),
    try
        Reports = [observe(F,A,Reason) || [F,A,Reason] <- binary_to_term(Bytes)],
        ok = file:write_file(Output,term_to_binary(Reports))
    after logger:remove_primary_filter(audit) end.

observe(F,A,Reason) ->
    {P,Ref} = spawn_monitor(proc_lib,F,A),
    case F of hibernate -> P ! wake; _ -> ok end,
    receive {'DOWN',Ref,process,P,Reason} -> ok after 3000 -> error({down,F,A}) end,
    receive {report,P,Own} ->
        io:format("~p ~w ~w ~w ~w~n",[F,proplists:get_value(heap_size,Own),
           proplists:get_value(stack_size,Own),proplists:get_value(reductions,Own),
           proplists:get_value(message_queue_len,Own)]),
        Own
    after 100 -> normal = Reason, io:format("~p normal~n",[F]), []
    end.
