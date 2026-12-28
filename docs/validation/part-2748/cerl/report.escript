#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

%% Run only on local results produced by run.ps1. The ETF files include
%% controlled test data and compiled OTP suite helpers.
main([Root]) ->
    Modules = lists:sort([filename:basename(F, "-Managed.json")
                          || F <- filelib:wildcard(filename:join(Root, "*-Managed.json"))]),
    ["cerl"] = Modules,
    Entries = [module_report(Root, Name) || Name <- Modules],
    Lines = binary:split(read(Root,"isolated-assemblies.txt"),<<"\n">>,[global]),
    Host = case filelib:is_regular(filename:join(Root, "host.json")) of
        false -> null;
        true ->
            #{<<"Tests">> := Tests} = json:decode(read(Root,"host.json")),
            true = lists:all(fun(#{<<"Status">> := Status}) -> Status =:= <<"Passed">> end,Tests),
            [Name || #{<<"Name">> := Name} <- Tests]
    end,
    Summary = #{otp => <<"29.2.1">>, erts => <<"17.1.4">>, sdk => <<"10.0.400">>,
                sourceCommit => <<"6c3c93a67d57d665c2fe204fcf587cb22eaf328f">>,
                modules => Entries,
                isolatedAssemblies => [string:trim(Line) || Line <- Lines, string:trim(Line) =/= <<>>],
                focusedTestsPassed => Host},
    ok = file:write_file(filename:join(Root, "results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]).

module_report(Root, Name) ->
    Data = read(Root,Name ++ ".etf"),
    {Mod,Exports,Imports,Cases,Digest} = binary_to_term(Data),
    Name = atom_to_list(Mod),
    Compiler = "src/Otp/Original/Development/Erlang.Otp.Compiler.Beam/Otp",
    Vendor = "src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp",
    ImageHash = hash(read(Compiler,"ebin/" ++ Name ++ ".beam")),
    ImageHash = list_to_binary(Digest),
    {Mod,Helpers,SuiteRows} = binary_to_term(read(Root,Name ++ "-suite.etf")),
    Expected = length(Cases),
    Failures = length([ok || {_,_,{exception,_,_,_}} <- Cases]),
    SuiteCount = length(SuiteRows),
    SourceHashes = maps:from_list([{list_to_binary(File),hash(read(Root,File))}
                                   || File <- ["core_SUITE.erl","compile_SUITE.erl","nif.erl"]]),
    HelperImages = [#{module => M, beamSha256 => hash(Beam), imports => Imports0}
                    || {M,Beam,Imports0} <- Helpers],
    #{<<"total">> := SuiteCount, <<"passed">> := SuiteCount,
      <<"backend">> := <<"Managed">>, <<"ManagedOnly">> := false, <<"failures">> := []} =
        json:decode(read(Root,Name ++ "-Suite.json")),
    Backend = fun(Mode,Owner,Strict) ->
        #{<<"backend">> := Owner, <<"ManagedOnly">> := Strict,
          <<"total">> := Expected, <<"passed">> := Expected,
          <<"results">> := Expected,
          <<"exceptions">> := Failures, <<"traces">> := Failures,
          <<"beamSha256">> := ImageHash, <<"failures">> := [],
          <<"BacktraceDepth">> := 32} = Row =
            json:decode(read(Root,Name ++ "-" ++ Mode ++ ".json")),
        maps:without([<<"module">>,<<"exports">>,<<"imports">>,<<"beamSha256">>,<<"failures">>],Row)
    end,
    #{module => Mod, sourceSha256 => hash(read(Compiler, "src/" ++ Name ++ ".erl")),
      headerSha256 => hash(read(Compiler,"src/core_parse.hrl")),
      ioSourceSha256 => hash(read(Vendor,"io_lib.erl")),
      beamSha256 => ImageHash, captureSha256 => hash(Data),
      exports => [format("~p/~p",[F,A]) || {F,A} <- lists:sort(Exports)],
      imports => [format("~p:~p/~p",[M,F,A]) || {M,F,A} <- lists:sort(Imports)],
      corpusByMfa => [mfa_report(F,A,Cases) || {F,A} <- lists:sort(Exports)],
      managed => Backend("Managed",<<"Managed">>,true),
      original => Backend("Beam",<<"Beam">>,false),
      isolated => Backend("Isolated",<<"Managed">>,true),
      suiteSourceSha256 => SourceHashes,
      mixedHelpers => HelperImages,
      mixedSuitePassed => [#{index => I, mfa => format("~p:~p/~p",[M,F,length(Args)])}
                           || {I,{M,F,Args,_}} <- lists:enumerate(SuiteRows)]}.

mfa_report(F,A,Cases) ->
    Rows = [Result || {Name,Args,Result} <- Cases, Name =:= F, length(Args) =:= A],
    N = length(Rows),
    Errors = length([ok || {exception,_,_,_} <- Rows]),
    true = N > Errors,
    #{mfa => format("cerl:~p/~p",[F,A]), cases => N, values => N - Errors,
      exceptions => Errors}.

hash(Data) -> binary:encode_hex(crypto:hash(sha256,Data)).
format(Format, Args) -> unicode:characters_to_binary(io_lib:format(Format,Args)).

read(Root,Name) ->
    {ok,Bytes} = file:read_file(filename:join(Root,Name)),
    Bytes.
