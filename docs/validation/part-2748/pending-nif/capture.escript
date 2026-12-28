#!/usr/bin/env escript
-mode(compile).

main([Source,Dir,Publish]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    {win32,nt} = os:type(),
    Root = code:root_dir(),
    {ok,Version} = file:read_file(filename:join([Root,"releases","29","OTP_VERSION"])),
    "29.2.1" = string:trim(binary_to_list(Version)),
    Alias = list_to_atom(Publish),
    true = is_boolean(Alias),
    Target = filename:join(Source,"pending_name_target.erl"),
    [Current,Next] = [begin
        {ok,pending_name_target,Bin} = compile:file(Target,[binary,report_errors|Options]),
        Bin
    end || Options <- [[],[{d,'PENDING'}]]],
    Probe = filename:join(Source,"pending_name_probe.erl"),
    {ok,pending_name_probe,Image} = compile:file(Probe,[binary,report_errors]),
    {module,pending_name_probe} = code:load_binary(pending_name_probe,Probe,Image),
    Write = fun(Name,Data) ->
        ok = file:write_file(filename:join(Dir,Name),Data,[exclusive])
    end,
    Write("first.beam",Current),
    Write("next.beam",Next),
    Write("probe.beam",Image),
    %% filename:join/2 lowercases a drive letter. Keep the supplied caller
    %% spelling because it is part of the error payload on both engines.
    File = Dir ++ "/first.beam",
    true = filelib:is_regular(File),
    Path = File ++ "/absent",
    Answer = pending_name_probe:run(Current,Next,Path,Alias),
    {Who,_} = element(4,Answer),
    Who = case Alias of true -> pending; false -> current end,
    Write("expected.etf",term_to_binary(Answer)),
    io:format("ok published=~p marker=~p~n",[Alias,Who]).
