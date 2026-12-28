#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

-include("linked_report.hrl").
-include("traversal_report.hrl").
-include("control_report.hrl").
-include("service_report.hrl").
-include("server_report.hrl").
-include("manager_report.hrl").
-include("library_report.hrl").
-include("compiler_report.hrl").
-include("types_report.hrl").
-include("assembler_report.hrl").
-include("sharing_report.hrl").
-include("ssa_report.hrl").
-include("call_type_report.hrl").
-include("data_report.hrl").
-include("fread_report.hrl").
-include("xml_export_report.hrl").
-include("utility_report.hrl").
-include("annotation_report.hrl").

%% Only read locally built fixture and replay reports.
main(["--data",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (data_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"data-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--assembler",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (assembler_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"assembler-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--sharing",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (sharing_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"sharing-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--ssa",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (ssa_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"ssa-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--call-types",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (call_type_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"call-types-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--annotations",Run]) ->
    Summary = annotation_summary(Run),
    ok = file:write_file(filename:join(Run,"annotations-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--xml-export",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (xml_export_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"xml-export-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--utilities",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (utility_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"utility-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--types",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (types_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"types-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main(["--compiler",Run]) ->
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit} = json:decode(Manifest),
    Summary = (compiler_summary(Run,Manifest))#{otp => <<"29.2.1">>,erts => <<"17.1.4">>,
        sdk => <<"10.0.400">>,sourceCommit => Commit,manifestSha256 => hash(Manifest)},
    ok = file:write_file(filename:join(Run,"compiler-results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]);
main([Run]) ->
    Plan = "tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json",
    Manifest = read(Plan),
    #{<<"Otp">> := <<"29.2.1">>, <<"Commit">> := Commit, <<"ModuleCount">> := 28,
      <<"FunctionCount">> := 43, <<"Modules">> := Description} = json:decode(Manifest),
    Bytes = file(Run,"direct-otp.etf"),
    Captures = binary_to_term(Bytes),
    {Beam,Active,Consumer,Callers} = binary_to_term(file(Run,"consumer.etf")),
    Active = lists:sort([M || {M,_,_,_,_,_} <- Captures]),
    Direct = lists:sort(lists:append([rows(M,Cases) || {M,_,_,_,_,Cases} <- Captures])),
    Connected = lists:sort([{M,F,length(Args),element(1,Result)} || {M,F,Args,Result} <- Consumer]),
    true = groups(Direct) =:= groups(Connected),
    Reports = [verify(Run,Mode,Direct,Captures) || Mode <- ["Managed","Beam","Isolated"]],
    Mixed = verify(Run,"Connected",Connected,Captures),
    #{<<"consumers">> := Extra} = Mixed,
    true = [#{<<"Module">> => atom_to_binary(M), <<"ImageSha256">> => hash(Image),
              <<"Passed">> => length(Tests0)} || {M,Image,_,Tests0} <- Callers] =:= Extra,
    FullDigest = hash(file(Run,"beam_debug_info_SUITE.beam")),
    #{<<"imageSha256">> := FullDigest} = Admission = json:decode(file(Run,"admission.json")),
    Modules = [module(Info,Captures,Direct,Connected) || Info <- Description],
    Assemblies = binary:split(file(Run,"isolated-assemblies.txt"),<<"\n">>,[global]),
    Negative = binary_to_integer(string:trim(file(Run,"rejections.txt"))),
    Tests = case filelib:is_regular(filename:join(Run,"host.json")) of
        false -> null;
        true ->
            #{<<"Tests">> := Host} = json:decode(file(Run,"host.json")),
            true = lists:all(fun(#{<<"Status">> := S}) -> S =:= <<"Passed">> end,Host),
            [Name || #{<<"Name">> := Name} <- Host]
    end,
    Summary = #{otp => <<"29.2.1">>, erts => <<"17.1.4">>, sdk => <<"10.0.400">>,
                sourceCommit => Commit, manifestSha256 => hash(Manifest),
                directCaptureSha256 => hash(Bytes), consumerImageSha256 => hash(Beam),
                testSourceSha256 => hash(file(Run,"beam_debug_info_SUITE.erl")),
                fullSuiteAdmission => Admission,
                linked => linked_summary(Run,Manifest),
                traversal => traversal_summary(Run,Manifest),
                control => control_summary(Run,Manifest),
                service => service_summary(Run,Manifest),
                server => server_summary(Run,Manifest),
                manager => manager_summary(Run,Manifest),
                library => library_summary(Run,Manifest),
                compiler => compiler_summary(Run,Manifest),
                types => types_summary(Run,Manifest),
                assembler => assembler_summary(Run,Manifest),
                sharing => sharing_summary(Run,Manifest),
                ssa => ssa_summary(Run,Manifest),
                callTypes => call_type_summary(Run,Manifest),
                data => data_summary(Run,Manifest),
                xmlExport => xml_export_summary(Run,Manifest),
                utilities => utility_summary(Run,Manifest),
                annotations => annotation_summary(Run),
                listKeys => keys_summary(Run),
                listPrefix => prefix_summary(Run),
                listTails => tails_summary(Run),
                monitorNodes => monitor_summary(Run),
                negativeGeneratorCases => Negative, moduleCount => length(Modules),
                mfaCount => length(groups(Direct)), modes => Reports ++ [Mixed],
                isolatedAssemblies => [string:trim(A) || A <- Assemblies,string:trim(A) =/= <<>>],
                focusedTestsPassed => Tests, modules => Modules},
    ok = file:write_file(filename:join(Run,"results.json"),
                         [string:trim(iolist_to_binary(json:format(Summary))),"\n"]).

groups(Cases) -> lists:usort([{M,F,A} || {M,F,A,_} <- Cases]).
rows(M,Cases) -> [{M,F,length(Args),element(1,Result)} || {F,Args,Result} <- Cases].

counts(M,F,A,Cases) ->
    Values = [R || {Mod,Fn,N,R} <- Cases, {M,F,A} =:= {Mod,Fn,N}],
    N = length(Values),
    E = length([exception || exception <- Values]),
    %% A base class without a parent unconditionally raises badtype.
    case {M,F,A} of
        {wxDataObject,parent_class,1} -> {19,19} = {N,E};
        _ -> true = N > E
    end,
    {N,E}.

verify(Run,Mode,Cases,Captures) ->
    28 = length(Captures),
    43 = length(groups(Cases)),
    verify(Run,Mode,Cases,Captures,"").

verify(Run,Mode,Cases,Captures,Prefix) ->
    ModuleCount = length(Captures),
    N = length(Cases),
    E = length([exception || {_,_,_,exception} <- Cases]),
    IsStrict = Mode =:= "Managed" orelse Mode =:= "Isolated",
    Kind = case Mode of "Beam" -> <<"Beam">>; _ -> <<"Managed">> end,
    #{<<"total">> := N, <<"passed">> := N, <<"results">> := N, <<"exceptions">> := E,
      <<"traces">> := E, <<"moduleCount">> := ModuleCount, <<"ManagedOnly">> := IsStrict,
      <<"entries">> := Entries, <<"owners">> := Owners, <<"failures">> := []} =
        Result = json:decode(file(Run,Prefix ++ Mode ++ ".json")),
    Expected = groups(Cases),
    Expected = lists:sort([begin
        #{<<"module">> := M, <<"function">> := F, <<"arity">> := A, <<"total">> := Total,
          <<"passed">> := Total, <<"exceptions">> := Failures, <<"traces">> := Failures} = Item,
        Key = {binary_to_atom(M),binary_to_atom(F),A},
        {Total,Failures} = counts(binary_to_atom(M),binary_to_atom(F),A,Cases),
        Key
    end || Item <- Entries]),
    Identities = [begin
        Name = atom_to_binary(Mod),
        [#{<<"backend">> := Kind, <<"InputSha256">> := Input, <<"assemblies">> := Assemblies}] =
            [Row || #{<<"Module">> := Recorded} = Row <- Owners, Recorded =:= Name],
        case Mode of
            "Beam" -> Input = list_to_binary(Digest);
            _ -> true = Assemblies =/= []
        end,
        Assemblies
    end || {Mod,_,Digest,_,_,_} <- Captures],
    (maps:without([<<"entries">>,<<"failures">>,<<"owners">>],Result))#{
        selectedAssemblies => lists:usort(lists:append(Identities))}.

module(#{<<"Input">> := #{<<"Module">> := Name, <<"ImageSha256">> := Digest, <<"Sha256">> := Source},
         <<"Generated">> := File, <<"GeneratedSha256">> := Generated, <<"Functions">> := Functions},
       Captures,Direct,Connected) ->
    M = binary_to_atom(Name),
    {M,_,Stored,Exports,Imports,_} = lists:keyfind(M,1,Captures),
    Digest = list_to_binary(Stored),
    Generated = hash(read(File)),
    Expected = lists:sort([fa(F,A) || {F,A} <- Exports]),
    Expected = lists:sort([Entry || #{<<"Mfa">> := Entry, <<"RegistryCalls">> := []} <- Functions]),
    Details = [begin
        {Total,Exceptions} = counts(M,F,A,Direct),
        {Mixed,Thrown} = counts(M,F,A,Connected),
        #{mfa => fa(F,A), calls => Total, values => Total - Exceptions,
          exceptionStacks => Exceptions, connected => Mixed, connectedExceptions => Thrown}
    end || {F,A} <- Exports],
    #{module => Name, sourceSha256 => Source, beamSha256 => Digest,
      generatedSha256 => Generated, originalImportCount => length(Imports), entries => Details}.

fa(F,A) -> iolist_to_binary([atom_to_binary(F),"/",integer_to_binary(A)]).
hash(Bin) -> binary:encode_hex(crypto:hash(sha256,Bin)).
file(Root,Name) -> read(filename:join(Root,Name)).
read(Path) ->
    {ok,Bytes} = file:read_file(Path),
    Bytes.
