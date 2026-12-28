#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

%% Read the vendored .app and BEAM chunks without loading any guest module.
%% Count only direct generated providers. Other providers have a separate
%% runtime inventory, and this report makes no claims about their readiness.
main([Output]) ->
    Base = "src/Otp/Original/Data/Erlang.Otp.Xmerl.Beam/Otp/ebin/",
    App = Base ++ "xmerl.app",
    {ok,[{application,xmerl,Attrs}]} = file:consult(App),
    "2.2.1" = proplists:get_value(vsn,Attrs),
    Modules = lists:sort(proplists:get_value(modules,Attrs)),
    35 = length(Modules),
    Modules = lists:sort([list_to_atom(filename:basename(F,".beam")) ||
                          F <- filelib:wildcard(Base ++ "*.beam")]),
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Otp">> := <<"29.2.1">>} = Plan = json:decode(Manifest),
    Providers = [{binary_to_atom(Name),Row} || {Key,Rows} <- maps:to_list(Plan),
                 lists:suffix("Modules",binary_to_list(Key)), is_list(Rows),
                 #{<<"Input">> := #{<<"Application">> := <<"xmerl">>,<<"Module">> := Name}} = Row <- Rows],
    Names = lists:usort([M || {M,_} <- Providers]),
    [] = Names -- Modules,
    true = length(Names) =:= length(Providers),
    Rows = [inspect(Base,M,Modules,Providers) || M <- Modules],
    277 = Entries = lists:sum([length(Api) || #{exports := Api} <- Rows]),
    Generated = lists:sum([length(Api) || #{generated := true,exports := Api} <- Rows]),
    Report = #{application => xmerl, version => <<"2.2.1">>, otp => <<"29.2.1">>,
               applicationSha256 => hash(read(App)),manifestSha256 => hash(Manifest),
               moduleCount => length(Rows), exports => Entries, generatedModules => length(Providers),
               generatedExports => Generated, missingGeneratedModules => length(Modules -- Names),
               missingGeneratedExports => Entries - Generated,modules => Rows},
    ok = file:write_file(Output,[string:trim(iolist_to_binary(json:format(Report))),10]),
    io:format("~p/~p Xmerl modules and ~p/~p exports in generated providers~n",
              [length(Providers),length(Rows),Generated,Entries]).

inspect(Base,M,Modules,Providers) ->
    Bytes = read(Base ++ atom_to_list(M) ++ ".beam"),
    Sha = hash(Bytes),
    {ok,{M,[{exports,Exports},{imports,Imports}]}} = beam_lib:chunks(Bytes,[exports,imports]),
    Api = lists:sort([fa(F,A) || {F,A} <- Exports -- [{module_info,0},{module_info,1}]]),
    2 = length(Exports) - length(Api),
    Local = lists:sort([mfa(N,F,A) || {N,F,A} <- Imports, lists:member(N,Modules)]),
    Foreign = lists:sort([mfa(N,F,A) || {N,F,A} <- Imports, not lists:member(N,Modules),
                         N =/= erlang orelse F =/= get_module_info]),
    Status = case lists:keyfind(M,1,Providers) of
        false -> #{generated => false};
        {M,#{<<"Input">> := #{<<"Exports">> := Promised,<<"ImageSha256">> := Sha,<<"Imports">> := Linked},
             <<"Functions">> := Functions, <<"Generated">> := Path, <<"GeneratedSha256">> := Generated}} ->
            Api = lists:sort(Promised),
            Api = lists:sort([Key || #{<<"Mfa">> := Key} <- Functions]),
            Linked = lists:sort([mfa(N,F,A) || {N,F,A} <- Imports]),
            Generated = hash(read(Path)),
            #{generated => true,generatedSha256 => Generated}
    end,
    Status#{module => M,imageSha256 => Sha,exports => Api,xmerlImports => Local,externalImports => Foreign}.

read(Path) ->
    {ok,Bin} = file:read_file(Path),
    Bin.

fa(F,A) -> iolist_to_binary([atom_to_binary(F),$/,integer_to_binary(A)]).
mfa(M,F,A) -> iolist_to_binary([atom_to_binary(M),$:,fa(F,A)]).
hash(Bin) -> binary:encode_hex(crypto:hash(sha256,Bin)).
