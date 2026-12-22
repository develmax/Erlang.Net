#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Root, Output, Contracts]) ->
    {ok, Bytes} = file:read_file(Contracts),
    ok = file:make_dir(Output),
    ok = file:set_cwd(Root),
    Dirs = lists:usort([filename:dirname(binary_to_list(F)) ||
        #{<<"retained">> := <<"tests/",_/binary>> = F} <- json:decode(Bytes),
        filename:dirname(binary_to_list(F)) =/= "tests/Erlang.Tests/Resources/Beam"]),
    true = lists:all(fun(D) -> not lists:member("..",filename:split(D)) end,Dirs),
    Files = fun(Glob) -> lists:usort(lists:append([filelib:wildcard(filename:join(D, Glob)) || D <- Dirs])) end,
    Paths = [filename:join(code:lib_dir(App), P) || App <- [reltool,ssl,kernel], P <- ["src","include"]],
    Modules = Files("*.erl") -- ["tests/Erlang.Tests/Resources/DetsReopened/capture.erl"],
    run(Modules, Files("*.beam"), Output, [debug_info | [{i,P} || P <- Paths]]);
main([Root, Output]) ->
    ok = file:make_dir(Output),
    ok = file:set_cwd(Root),
    Sources = lists:sort(filelib:fold_files(".", "\\.erl$", true, fun(F,A) -> [F|A] end, [])),
    Include = filename:join([Output,"include","beam_docs_types.hrl"]),
    ok = filelib:ensure_dir(Include),
    {ok,_} = file:copy("beam_docs_types.hrl", Include),
    Paths = [Output | lists:append([filelib:wildcard(filename:join(code:lib_dir(App), P)) ||
        App <- [wx,megaco,ssl], P <- ["include","src","src/engine","src/gen"]])],
    Beams = filelib:fold_files(".", "\\.beam$", true, fun(F,A) -> [F|A] end, []),
    run(Sources, Beams, Output, [{i,P} || P <- Paths]).

run(Sources, Beams, Output, Options) ->
    Entries = [fixture(F, Output, Options) || F <- Sources],
    Counts = lists:foldl(fun(#{status := S}, M) ->
        maps:update_with(S, fun(N) -> N+1 end, 1, M)
    end, #{}, Entries),
    Retained = [list_to_binary(F) || F <- Beams, not filelib:is_regular(filename:rootname(F) ++ ".erl")],
    ok = file:write_file(filename:join(Output,"fixtures.json"),
                         json:encode(#{files => Entries, counts => Counts, binaryOnly => lists:sort(Retained),
                                       compiler => iolist_to_binary(erlang:system_info(system_version))}), [exclusive]),
    io:format("~p sources ~p~n", [length(Sources),Counts]),
    true = length(Sources) > 0.

fixture(F, Output, Includes) ->
    Old = filename:rootname(F) ++ ".beam",
    Row = #{source => list_to_binary(F), retained => filelib:is_regular(Old)},
    case compile:file(F,[binary,return_errors,return_warnings,deterministic|Includes]) of
        {ok, Module, Binary, _} when is_binary(Binary) ->
            Dest = filename:join(Output,Old),
            ok = filelib:ensure_dir(Dest),
            ok = file:write_file(Dest, Binary, [exclusive]),
            Status = case file:read_file(Old) of
                {ok,Binary} -> identical;
                {ok,_} -> changed;
                {error,enoent} -> new
            end,
            Row#{status => Status, module => Module,
                 sha256 => binary:encode_hex(crypto:hash(sha256,Binary))};
        Error ->
            Row#{status => review, diagnostic => iolist_to_binary(io_lib:format("~0P",[Error,10]))}
    end.
