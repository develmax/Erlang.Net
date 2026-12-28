#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
-define(M,raw_file_io_delayed).
-define(F,"delayed-owner.bin").

main([Output]) ->
    "29" = erlang:system_info(otp_release),
    {error,enoent} = file:read_file_info(?F),
    Rows = [{Reason,episode(Reason)} || Reason <- [close,normal,problem,kill,external,held,worker,large,large_close]],
    ok = file:write_file(Output,term_to_binary(Rows,[deterministic]),[exclusive]),
    io:format("~p ownership episodes~n",[length(Rows)]).

episode(Kind) ->
    Parent = self(),
    {Owner,Ref} = spawn_monitor(fun() ->
        {Size,Payload} = case Kind of
            Name when Name == large; Name == large_close ->
                {8192,[binary:copy(<<"a">>,3000),98,binary:copy(<<"c">>,2300)]};
            _ -> {64,[<<"a">>,98,<<"c">>]}
        end,
        {ok,Fd={file_descriptor,?M,Data}} = file:open(?F,[raw,binary,write,{delayed_write,Size,60000}]),
        ok = file:write(Fd,Payload),
        case Kind of
            held -> acquired = prim_buffer:try_lock(maps:get(buffer,Data));
            _ -> ok
        end,
        Parent ! {ready,Fd},
        receive done -> ok after 5000 -> exit(no_control) end,
        case Kind of
            close -> ok = file:close(Fd);
            large_close -> ok = file:close(Fd);
            problem -> exit(problem);
            kill -> exit(kill);
            _ -> ok
        end
    end),
    Fd = receive {ready,Device} -> Device
         after 5000 -> error(no_device)
         end,
    {file_descriptor,?M,#{pid:=Worker}} = Fd,
    WorkerRef = monitor(process,Worker),
    true = erlang:garbage_collect(Owner),
    true = erlang:garbage_collect(Worker),
    true = erlang:garbage_collect(),
    Before = {file:read_file(?F),probe(Fd)},
    case Kind of
        external -> exit(Owner,kill);
        worker -> exit(Worker,kill),Owner ! done;
        _ -> Owner ! done
    end,
    OwnerReason = wait_down(Ref,Owner),
    WorkerReason = wait_down(WorkerRef,Worker),
    After = {file:read_file(?F),probe(Fd)},
    ok = file:delete(?F),
    {Before,OwnerReason,WorkerReason,After}.

wait_down(Ref,Pid) ->
    receive {'DOWN',Ref,process,Pid,Why} -> Why
    after 5000 -> error(missing_down)
    end.

probe(Fd) ->
    [try apply(file,F,[Fd|Args]) catch Class:Reason -> {exception,Class,Reason} end
     || {F,Args} <- [{write,[[]]},{write,[<<"x">>]},{read,[1]},{position,[cur]},{close,[]}]].
