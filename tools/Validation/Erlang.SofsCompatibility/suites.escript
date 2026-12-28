#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

main([Directory]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    <<"29.2.1">> = string:trim(element(2,file:read_file(Version))),
    Source = filename:join(Directory, "sofs_SUITE.erl"),
    {ok,Data} = file:read_file(Source),
    <<"60E5A71B71367492CCE7BEF49425742D1785E39BCB733DCB3D244AAA9E7D00AB">> =
        binary:encode_hex(crypto:hash(sha256,Data)),
    {ok,sofs_SUITE,Beam} = compile:file(Source,[binary,deterministic,report_errors]),
    {module,sofs_SUITE} = code:load_binary(sofs_SUITE,Source,Beam),
    {ok,{sofs_SUITE,[{imports,Imports}]}} = beam_lib:chunks(Beam,[imports]),
    Cases = [{Group,Name,apply(sofs_SUITE,Name,[[]])}
             || {Group,[],Names} <- sofs_SUITE:groups(), Name <- Names],
    Path = filename:join(Directory,"sofs-suite.etf"),
    Groups = lists:usort([M || {M,_,_} <- Imports]),
    Fixture = {sofs,[{sofs_SUITE,Beam,Groups}],Cases},
    ok = file:write_file(Path,term_to_binary(Fixture,[{minor_version,2}])),
    io:format("sofs_SUITE ~p cases, ~p, returns ~p~n",
              [length(Cases),Groups,lists:usort([Value || {_,_,Value} <- Cases])]).
