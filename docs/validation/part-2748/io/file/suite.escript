#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

main([SuiteDir, Output]) ->
    {win32,nt} = os:type(),
    {ok,[]} = file:list_dir("."),
    ok = logger:set_primary_config(level, emergency),
    {module,file_SUITE} = code:load_abs(filename:join(SuiteDir,"file_SUITE")),
    Names = [list_dir_error,file_info_bad,read_link_info_for_non_link,old_io_protocol,open_errors,exclusive,read_write_file,interleaved_read_write,list_dir,read_ahead],
    Results = [one(Name, SuiteDir) || Name <- Names],
    ok = file:write_file(Output, term_to_binary({Results,snapshot(".")},[deterministic]), [exclusive]).

one(Name, Suite) ->
    Priv = filename:absname(atom_to_list(Name)),
    ok = file:make_dir(Priv),
    Config = [{priv_dir,Priv}, {data_dir, Suite}],
    {Pid,Ref} = spawn_monitor(fun() ->
        Config = file_SUITE:init_per_testcase(Name, Config),
        ok = apply(file_SUITE, Name, [Config]),
        Config = file_SUITE:end_per_testcase(Name, Config)
    end),
    receive
        {'DOWN',Ref,process,Pid,normal} -> io:format("~p ok~n",[Name]), {Name,ok};
        {'DOWN',Ref,process,Pid,Reason} -> exit({Name,Reason})
    after 60000 -> exit({timeout,Name})
    end.

snapshot(Dir) ->
    {ok,Names} = file:list_dir(Dir),
    [{Name, case file:read_file(filename:join(Dir,Name)) of
                {ok,Data} -> Data;
                {error,eisdir} -> snapshot(filename:join(Dir,Name))
            end}
        || Name <- lists:sort(Names)].
