#!/usr/bin/env escript
%%! +S 1:1 +A 1
-mode(compile).

main([SuiteDir, Output]) ->
    {win32,nt} = os:type(),
    {ok,[]} = file:list_dir("."),
    {module,ram_file_SUITE} = code:load_abs(filename:join(SuiteDir,"ram_file_SUITE")),
    Names = [open_modes,pread_pwrite,position,truncate,sync,get_file_and_size,large_file_errors,large_file_light],
    true=Names++[large_file_heavy]=:=ram_file_SUITE:all(),
    Results = [one(Name, SuiteDir) || Name <- Names],
    {ok,<<"TAG">>} = file:read_file(filename:join("large_file_light","large_file_light")),
    ok = file:write_file(Output, term_to_binary({Results,snapshot(".")},[deterministic]), [exclusive]).

one(Name, Suite) ->
    Priv = filename:absname(atom_to_list(Name)),
    ok = file:make_dir(Priv),
    Config = [{priv_dir,Priv}, {data_dir, Suite}],
    Leader=spawn_link(fun()->collect([]) end),
    {Pid,Ref} = spawn_monitor(fun() ->
        true=group_leader(Leader,self()),
        Config = ram_file_SUITE:init_per_testcase(Name, Config),
        ok = apply(ram_file_SUITE, Name, [Config]),
        Config = ram_file_SUITE:end_per_testcase(Name, Config)
    end),
    receive
        {'DOWN',Ref,process,Pid,normal} ->
            Leader!{finish,self()},
            receive {Leader,Messages} ->
                io:format("~p ok ~p io requests~n",[Name,length(Messages)]),
                {Name,ok,Messages}
            after 10000 -> exit({missing_session,Name}) end;
        {'DOWN',Ref,process,Pid,Reason} -> exit({Name,Reason})
    after 60000 -> exit({timeout,Name})
    end.

collect(Rows)->
    receive
        {io_request,From,Reply,{put_chars,unicode,io_lib,format,[Format,Args]}=Request}
          when is_pid(From),is_list(Format),is_list(Args) ->
            From!{io_reply,Reply,ok},
            collect([Request|Rows]);
        {finish,Owner} -> Owner!{self(),lists:reverse(Rows)};
        Other -> exit({unexpected_io,Other})
    end.

snapshot(Dir) ->
    {ok,Names} = file:list_dir(Dir),
    [{Name, case file:read_file(filename:join(Dir,Name)) of
                {ok,Data} -> Data;
                {error,eisdir} -> snapshot(filename:join(Dir,Name))
            end}
        || Name <- lists:sort(Names)].
