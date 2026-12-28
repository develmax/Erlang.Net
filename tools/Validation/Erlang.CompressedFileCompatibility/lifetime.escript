#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
-define(M,raw_file_io_compressed).
-define(D,raw_file_io_deflate).
-define(I,raw_file_io_inflate).
-define(F,"compressed-\x{3A9}-\x{4E2D}.gz").

main([Target]) ->
    {error,enoent} = file:read_link_info(?F),
    Cases = [close,normal,problem,kill,external,worker,large,large_close,delayed,reader,plain],
    Rows = [{Kind,episode(Kind)} || Kind <- Cases],
    ok = file:write_file(Target,term_to_binary(Rows,[deterministic]),[exclusive]),
    io:format("~p ownership episodes~n",[length(Rows)]).

episode(Kind) ->
    Parent = self(),
    Modes = case Kind of
        reader -> ok = file:write_file(?F,zlib:gzip(<<"abc">>),[exclusive]), [read];
        plain -> ok = file:write_file(?F,<<"abc">>,[exclusive]), [read];
        delayed -> [write,{delayed_write,128,60000}];
        _ -> [write]
    end,
    {Owner,Ref} = spawn_monitor(fun() ->
        {ok,Fd} = file:open(?F,[raw,binary,compressed|Modes]),
        case Kind of
            Name when Name == large; Name == large_close ->
                ok = file:write(Fd,[binary:copy(<<"a">>,30000),98,binary:copy(<<"c">>,23000)]);
            Name when Name == reader; Name == plain ->
                {ok,<<"a">>} = file:read(Fd,1);
            _ -> ok = file:write(Fd,[<<"a">>,98,<<"c">>])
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
    Fd = receive {ready,Device} -> Device after 5000 -> error(no_device) end,
    {file_descriptor,?M,{Owner,Worker}} = Fd,
    WorkerRef = monitor(process,Worker),
    Nested = case Kind of
        delayed ->
            {opened,#{handle:={file_descriptor,raw_file_io_delayed,#{pid:=Pid}}}} = sys:get_state(Worker),
            {Pid,monitor(process,Pid)};
        _ -> none
    end,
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
    ChildReason = case Nested of
        {P,R} -> wait_down(R,P);
        none -> none
    end,
    After = {file:read_file(?F),probe(Fd)},
    ok = file:delete(?F),
    {Before,OwnerReason,WorkerReason,ChildReason,After}.

wait_down(Ref,Pid) ->
    receive {'DOWN',Ref,process,Pid,Why} -> Why
    after 5000 -> error(missing_down)
    end.

probe(Fd) ->
    [try apply(file,F,[Fd|Args]) catch Class:Reason -> {exception,Class,Reason} end
     || {F,Args} <- [{write,[[]]},{write,[<<"x">>]},{read,[1]},{position,[cur]},{close,[]}]].
