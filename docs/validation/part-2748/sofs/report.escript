#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

%% Run only on local results produced by run.ps1. The ETF files include
%% controlled test data and compiled OTP suite helpers.
main([Root]) ->
    Modules = lists:sort([filename:basename(F, "-Managed.json")
                          || F <- filelib:wildcard(filename:join(Root, "*-Managed.json"))]),
    ["sofs"] = Modules,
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
    Vendor = "src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp",
    ImageHash = hash(read(Vendor,Name ++ ".beam")),
    ImageHash = list_to_binary(Digest),
    {Mod,_,SuiteRows} = binary_to_term(read(Root,Name ++ "-suite.etf")),
    Expected = length(Cases),
    Failures = length([ok || {_,_,{exception,_,_,_},_} <- Cases]),
    SuiteCount = length(SuiteRows),
    SuiteHash = hash(read(Root,"sofs_SUITE.erl")),
    Effects = length([ok || {_,_,_,[_|_]} <- Cases]),
    Graphs = length([ok || {F,_,_,_} <- Cases, F =:= family_to_digraph orelse F =:= digraph_to_family]),
    #{<<"total">> := SuiteCount, <<"passed">> := SuiteCount,
      <<"backend">> := <<"Managed">>, <<"ManagedOnly">> := false, <<"failures">> := []} =
        json:decode(read(Root,Name ++ "-Suite.json")),
    Backend = fun(Mode,Owner,Strict) ->
        #{<<"backend">> := Owner, <<"ManagedOnly">> := Strict,
          <<"total">> := Expected, <<"passed">> := Expected,
          <<"results">> := Expected, <<"effects">> := Expected,
          <<"exceptions">> := Failures, <<"traces">> := Failures,
          <<"beamSha256">> := ImageHash, <<"failures">> := [],
          <<"callbacks">> := Effects, <<"graphChecks">> := Graphs,
          <<"BacktraceDepth">> := 32} = Row =
            json:decode(read(Root,Name ++ "-" ++ Mode ++ ".json")),
        maps:without([<<"module">>,<<"exports">>,<<"imports">>,<<"beamSha256">>,<<"failures">>],Row)
    end,
    #{module => Mod, sourceSha256 => hash(read(Vendor, Name ++ ".erl")),
      beamSha256 => ImageHash, captureSha256 => hash(Data),
      exports => [format("~p/~p",[F,A]) || {F,A} <- lists:sort(Exports)],
      imports => [format("~p:~p/~p",[M,F,A]) || {M,F,A} <- lists:sort(Imports)],
      corpusByMfa => [mfa_report(F,A,Cases) || {F,A} <- lists:sort(Exports)],
      managed => Backend("Managed",<<"Managed">>,true),
      original => Backend("Beam",<<"Beam">>,false),
      isolated => Backend("Isolated",<<"Managed">>,true),
      suiteSourceSha256 => SuiteHash,
      mixedSuitePassed => [format("~p ~p",[V,F]) || {V,F,_} <- SuiteRows]}.

mfa_report(F,A,Cases) ->
    Rows = [{Result,Effects} || {Name,Args,Result,Effects} <- Cases,
                              Name =:= F, length(Args) =:= A],
    N = length(Rows),
    true = N > 0,
    Errors = length([ok || {{exception,_,_,_},_} <- Rows]),
    #{mfa => format("sofs:~p/~p",[F,A]), cases => N, values => N - Errors,
      exceptions => Errors, callbackCases => length([ok || {_,[_|_]} <- Rows])}.

hash(Data) -> binary:encode_hex(crypto:hash(sha256,Data)).
format(Format, Args) -> unicode:characters_to_binary(io_lib:format(Format,Args)).

read(Root,Name) ->
    {ok,Bytes} = file:read_file(filename:join(Root,Name)),
    Bytes.
