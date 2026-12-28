#!/usr/bin/env escript
%%! +S 1:1 +A 1
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).

main([Output]) ->
    "29" = erlang:system_info(otp_release),
    Ops = [{bc64,[-1]}, {seed58,[-1,0]}, {seed58,[1.0,1]}, {exro928_next,[{[1],[]}]}],
    Rows = [{Op,interrupt(Op)} || Op <- Ops],
    ok = file:write_file(Output,term_to_binary(Rows,[deterministic]),[exclusive]),
    io:format("~p interrupted operations~n",[length(Rows)]).

interrupt({Name,Args}) ->
    {Pid,Monitor} = spawn_opt(fun() -> apply(rand,Name,Args) end,
        [monitor,{max_heap_size,#{size=>262144,kill=>true,error_logger=>false}}]),
    try
        await_progress(Pid),
        true = is_process_alive(Pid),
        true = exit(Pid,kill),
        receive {'DOWN',Monitor,process,Pid,killed} -> killed
        after 5000 -> error(process_did_not_exit)
        end
    after exit(Pid,kill)
    end.

await_progress(Pid) ->
    case process_info(Pid,reductions) of
        {reductions,N} when N >= 128 -> ok;
        {reductions,_} -> erlang:yield(),await_progress(Pid);
        undefined -> error(unexpected_return)
    end.
