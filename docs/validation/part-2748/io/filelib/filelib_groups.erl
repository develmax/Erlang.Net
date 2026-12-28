%% SPDX-License-Identifier: Apache-2.0
%% Copyright Ericsson AB 2005-2025. All Rights Reserved.
%% Validation adapter for OTP-29.2.1 lib/stdlib/test/filelib_SUITE.erl,
%% wildcard_one/1, do_wildcard_1/2 and mkfiles/2. See licenses/OTP-LICENSE.txt.
-module(filelib_groups).
-export([run/3]).

run(generate, _Config, initial) ->
    _ = rand:seed(default,{1,2,3}),
    Data = [[31+rand:uniform(95) || _ <- lists:seq(1,rand:uniform(1024))] || _ <- names()],
    {Data,Data};
run(replay, Config, Data) ->
    Dir = proplists:get_value(priv_dir,Config),
    Paths = [filename:join(Dir,Name) || Name <- names()],
    [ok = file:write_file(P,Bytes) || {P,Bytes} <- lists:zip(Paths,Data)],
    ok = filelib_SUITE:del(Paths),
    {ok,initial};
run(setup, Config, initial) ->
    _ = rand:seed(default,{1,2,3}),
    Paths = filelib_SUITE:mkfiles(names(),proplists:get_value(priv_dir,Config)),
    ok = filelib_SUITE:del(Paths),
    {ok,initial};
run(Group, Config, State) ->
    {ok,OldCwd} = file:get_cwd(),
    Dir = filename:join(proplists:get_value(priv_dir, Config), "wildcard_one"),
    case State of
        initial ->
            ok = file:make_dir(Dir),
            _ = rand:seed(default,{1,2,3});
        Saved ->
            _ = rand:seed(Saved)
    end,
    Wcf0 = case Group of
        Mode when Mode =:= relative_loader; Mode =:= absolute_loader ->
            fun(Wc) ->
                filelib:wildcard(Wc, Dir, erl_prim_loader)
            end;
        Mode when Mode =:= relative_file; Mode =:= absolute_file ->
            ok = file:set_cwd(Dir),
            fun(Wc) ->
                L = filelib:wildcard(Wc),
                L = filelib:wildcard(filelib_SUITE:disable_prefix_opt(Wc)),
                L = filelib:wildcard(Wc, erl_prim_loader),
                L = filelib:wildcard(Wc, "."),
                L = filelib:wildcard(Wc, Dir),
                L = filelib:wildcard(filelib_SUITE:disable_prefix_opt(Wc), Dir),
                L = filelib:wildcard(Wc, Dir++"/.")
            end
    end,
    Wcf = case Group of
        Kind when Kind =:= absolute_file; Kind =:= absolute_loader ->
            fun(Wc0) ->
                Wc = Dir ++ "/" ++ Wc0,
                L = Wcf0(Wc),
                [filelib_SUITE:subtract_dir(N, Dir) || N <- L]
            end;
        _ -> Wcf0
    end,
    try filelib_SUITE:do_wildcard_2(Dir,Wcf) of
        ok ->
            ok = file:set_cwd(OldCwd),
            case Group of
                absolute_file -> ok = file:del_dir(Dir);
                _ -> ok
            end,
            Next = rand:export_seed(),
            {{ok,Next},Next}
    after
        ok = file:set_cwd(OldCwd)
    end.

names() ->
    ["abc","abcdef","glurf","a01","a02","a03","b00","c02","d19","a-","aA","aB"].
