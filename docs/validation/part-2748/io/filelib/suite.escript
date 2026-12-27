#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

main([Mode]) ->
    {win32,nt} = os:type(),
    ok = logger:set_primary_config(level,emergency),
    {ok, Current} = file:get_cwd(),
    {module,filelib_SUITE} = code:load_abs(filename:join(Current, "filelib_SUITE")),
    Config = filelib_SUITE:init_per_suite([{priv_dir,filename:join(Current,"Erlang")}]),
    Common = [wildcard_errors, otp_5960, ensure_path_single_dir, ensure_path_nested_dirs,
             ensure_path_binary_args, ensure_path_invalid_path, ensure_dir_eexist,
             ensure_path_relative_path, ensure_path_relative_path_dot_dot, safe_relative_path,
             fold_files],
    All = filelib_SUITE:all(),
    [] = (Common ++ [wildcard_one]) -- All,
    Data = case Mode of
        "groups" ->
            {module,filelib_groups} = code:load_abs(filename:join(Current,"filelib_groups")),
            Parts = [generate,replay,setup,relative_loader,absolute_loader,relative_file,absolute_file],
            {Values,_} = lists:mapfoldl(fun(Name,State) ->
                {Value,Next} = filelib_groups:run(Name,Config,State),
                {{Name,Value},Next}
            end,initial,Parts),
            io:format("Four supplemental wildcard traversals and three setup measurements~n"),
            Values;
        _ ->
            Cases = case Mode of "whole" -> Common ++ [wildcard_one]; "linked" -> Common end,
            Values = [{Name,run(Name,Config,Current)} || Name <- Cases],
            io:format("Official filelib_SUITE ~p of ~p direct invocations~n",[length(Values),length(All)]),
            Values
    end,
    ok = filelib_SUITE:end_per_suite(Config),
    ok = file:write_file("suite.etf",term_to_binary(Data,[deterministic]),[exclusive]).

run(Name,Config,Current) ->
    This = filelib_SUITE:init_per_testcase(Name,Config),
    case Name of
        Case when Case =:= wildcard_one; Case =:= fold_files ->
            _ = rand:seed(default, {1,2,3});
        _ -> ok
    end,
    try apply(filelib_SUITE,Name,[This])
    after
        ok = file:set_cwd(Current),
        ok = filelib_SUITE:end_per_testcase(Name,This)
    end.
