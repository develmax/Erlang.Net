#!/usr/bin/env escript
%%! +S 2:2
%% Independent validation with the target OTP's beam_lib. Never loads the images.
-mode(compile).
main([Repo, Stage]) ->
    {ok, Report} = file:read_file(filename:join(Stage, "report.json")),
    #{<<"tag">> := <<"OTP-", Version/binary>>, <<"beams">> := Count} = json:decode(Report),
    Root = code:root_dir(),
    {ok, Release} = file:read_file(filename:join([Root, "releases", erlang:system_info(otp_release), "OTP_VERSION"])),
    Version = string:trim(Release),
    {ok, Manifest} = file:read_file(filename:join(Stage, "import.json")),
    Items = [Path || #{<<"Target">> := Path} <- json:decode(Manifest), filename:extension(Path) =:= <<".beam">>],
    Count = length(Items),
    Rows = lists:flatmap(fun(Path) ->
        Old = filename:join(Repo, binary_to_list(Path)),
        New = filename:join([Stage, "candidate", binary_to_list(Path)]),
        {ok, {Module, Before}} = beam_lib:chunks(Old, [exports, imports]),
        {ok, {Module, After}} = beam_lib:chunks(New, [exports, imports]),
        true = atom_to_list(Module) =:= filename:basename(New, ".beam"),
        lists:flatmap(fun(Key) ->
            From = ordsets:from_list(proplists:get_value(Key, Before)),
            To = ordsets:from_list(proplists:get_value(Key, After)),
            [io_lib:format("~w\t~w\t~s\t~w~n", [Module, Key, Op, MFA]) ||
             {Op, Delta} <- [{"+", ordsets:subtract(To, From)}, {"-", ordsets:subtract(From, To)}],
             MFA <- Delta]
        end, [exports, imports])
    end, Items),
    ok = file:write_file(filename:join(Stage, "beam-api.tsv"),
                         ["module\ttable\tchange\tentry\n", Rows], [exclusive]),
    io:format("OTP ~s checked ~p image pairs, ~p table changes.~n", [Version, Count, length(Rows)]).
