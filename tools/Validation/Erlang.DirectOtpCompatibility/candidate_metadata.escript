#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

%% Read release identities and source locations as data. No candidate
%% module is loaded or called, and no debug-info backend is invoked.
main([Output]) ->
    <<"29.2.1">> = string:trim(read(filename:join(code:root_dir(),"releases/29/OTP_VERSION"))),
    "17.1.4" = erlang:system_info(version),
    #{<<"Modules">> := Inputs} = Plan = json:decode(read(filename:join(Output,"probe-draft.json"))),
    Complete = [metadata(Input) || Input <- Inputs],
    OutputFile = filename:join(Output,"probe-inputs.json"),
    ok = file:write_file(OutputFile,[json:encode(Plan#{<<"Modules">> := Complete}),"\n"]),
    io:format("~p source inputs pinned~n",[length(Complete)]).

read(Path) ->
    {ok,Bytes} = file:read_file(Path),
    Bytes.

metadata(#{<<"Module">> := Name, <<"Image">> := <<"src/Otp/Original/",_/binary>> = Path,
           <<"ImageSha256">> := Digest} = Input) ->
    false = lists:member(<<"..">>,binary:split(Path,<<"/">>,[global])),
    nomatch = binary:match(Path,<<"\\">>),
    Beam = read(Path),
    Digest = binary:encode_hex(crypto:hash(sha256,Beam)),
    {ok,{M,[{"Dbgi",Debug},{"FunT",Table},{atoms,Atoms}]}} =
        beam_lib:chunks(Beam,["Dbgi","FunT",atoms],[allow_missing_chunks]),
    Name = atom_to_binary(M),
    {debug_info_v1,erl_abstract_code,{Forms,_}} = binary_to_term(Debug),
    [{attribute,_,file,{File,_}}|_] = Forms,
    Source = unicode:characters_to_binary(File),
    case maps:find(<<"StackFile">>,Input) of
        {ok,Source} -> Input;
        error -> callbacks(M,Beam,Table,Atoms,Input#{<<"StackFile">> => Source})
    end.

callbacks(_,_,missing_chunk,_,Input) -> Input;
callbacks(_,_,<<0:32>>,_,Input) -> Input;
callbacks(M,Beam,<<Count:32,Table/binary>>,Atoms,Input) ->
    {ok,{M,Id}} = beam_lib:md5(Beam),
    <<Old:27,_/bits>> = Id,
    Functions = [begin
                     Old = Unique,
                     {N,F} = lists:keyfind(N,1,Atoms),
                     #{'Name' => atom_to_binary(F), 'Arity' => Arity,
                       'Index' => Index, 'Free' => Free}
                 end || <<N:32,Arity:32,_:32,Index:32,Free:32,Unique:32>> <= Table],
    Count = length(Functions),
    Input#{<<"Callbacks">> => Functions, <<"CallbackFingerprint">> => binary:encode_hex(Id)}.
