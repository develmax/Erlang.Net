#!/usr/bin/env escript
%%! +S 2:2 -noinput -noshell
-mode(compile).

%% Measurement only. The managed registry probe runs in a separate process.
main([Output]) ->
    Root = code:root_dir(),
    {ok, VersionText} = file:read_file(filename:join([Root, "releases", erlang:system_info(otp_release), "OTP_VERSION"])),
    Version = string:trim(VersionText),
    Relative = filelib:wildcard("lib/*", Root),
    Apps = [application(Root, Dir) || Dir <- Relative, filelib:is_dir(filename:join(Root, Dir))],
    Primary = lists:sort(filelib:wildcard("lib/*/ebin/*.beam", Root)),
    Extras = lists:sort(filelib:wildcard("lib/**/*.beam", Root) -- Primary),
    Preloaded = lists:sort(erlang:pre_loaded()),
    Snifs = lists:sort(erlang:system_info(snifs)),
    Available = [unicode:characters_to_binary(N) || {N, _, _} <- code:all_available(), N =/= atom_to_list(?MODULE)],
    Report = #{
        version => Version,
        erts => list_to_binary(erlang:system_info(version)),
        os => atom_to_binary(element(1, os:type())),
        wordSize => erlang:system_info(wordsize),
        applications => Apps,
        available => lists:sort(Available),
        snifs => lists:sort([mfa(Sig) || Sig <- Snifs]),
        preloaded => [#{name => name(M), exports => signatures(M:module_info(exports))} || M <- Preloaded],
        modules => [image(Root, P) || P <- Primary],
        supplementary => [image(Root, P) || P <- Extras]
    },
    ok = file:write_file(Output, [json:encode(Report), <<"\n">>]).

application(Root, Dir) ->
    [Application, Version] = string:split(filename:basename(Dir), "-", trailing),
    Result = #{name => list_to_binary(Application), version => list_to_binary(Version), directory => list_to_binary(Dir)},
    case filelib:wildcard(Dir ++ "/ebin/*.app", Root) of
        [] -> Result#{descriptor => null, declared => [], applications => []};
        [Path] ->
            {ok, [{application, App, Props}]} = file:consult(filename:join(Root, Path)),
            Application = atom_to_list(App),
            Version = proplists:get_value(vsn, Props),
            Result#{descriptor => list_to_binary(Path),
                     declared => lists:sort([name(M) || M <- proplists:get_value(modules, Props, [])]),
                     applications => lists:sort([name(A) || A <- proplists:get_value(applications, Props, [])])}
    end.

image(Root, Path) ->
    {ok, Bytes} = file:read_file(filename:join(Root, Path)),
    {ok, {M, [{exports, Exports}, {imports, Imports}]}} = beam_lib:chunks(Bytes, [exports, imports]),
    Base = filename:basename(Path, ".beam"),
    Base = atom_to_list(M),
    NifSites = case lists:any(fun({Mod, Fun, _}) -> Mod =:= erlang andalso Fun =:= nif_error end, Imports) of
        true ->
            {beam_file, M, _, _, _, Functions} = beam_disasm:file(Bytes),
            [{F, A} || {function, F, A, _, Ops} <- Functions, lists:any(fun nif_call/1, Ops)];
        false -> []
    end,
    #{name => name(M),
      beam => list_to_binary(Path),
      sha256 => binary:encode_hex(crypto:hash(sha256, Bytes)),
      exports => signatures(Exports),
      imports => lists:sort([mfa(I) || I <- Imports]),
      nifErrorSites => signatures(NifSites),
      builtins => signatures([{F,A} || {F,A} <- Exports, erlang:is_builtin(M, F, A)])}.

nif_call({call_ext_only, _, {extfunc, erlang, nif_error, _}}) -> true;
nif_call({call_ext_last, _, {extfunc, erlang, nif_error, _}, _}) -> true;
nif_call({call_ext, _, {extfunc, erlang, nif_error, _}}) -> true;
nif_call(_) -> false.

name(Atom) -> atom_to_binary(Atom, utf8).

signatures(Pairs) ->
    lists:sort([signature(F, A) || {F, A} <- Pairs]).

signature(F, A) ->
    <<(name(F))/binary, "/", (integer_to_binary(A))/binary>>.

mfa({M, F, A}) ->
    <<(name(M))/binary, ":", (signature(F, A))/binary>>.
