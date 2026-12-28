%% Part 2703 registered a handwritten implementation. These checks belong
%% beside the parser callers and do not increase any generated module count.
annotation_summary(Run) ->
    Input = read("tools/Validation/Erlang.DirectOtpCompatibility/annotation-inputs.json"),
    #{<<"Otp">> := <<"29.2.1">>,<<"Commit">> := <<"6c3c93a67d57d665c2fe204fcf587cb22eaf328f">>,
      <<"Modules">> := [#{<<"Module">> := <<"erl_anno">>,<<"ImageSha256">> := Image,
                           <<"Sha256">> := Source,<<"Image">> := ImageFile,<<"Source">> := SourceFile,
                           <<"Imports">> := ImportNames,<<"Exports">> := Names}]} = json:decode(Input),
    Source = hash(read(SourceFile)),
    Image = hash(read(ImageFile)),
    Bytes = file(Run,"annotations.etf"),
    <<"68886AB37E8B3000F4A7976D703F6A862C4A217CFD16EE714ABAB6EB21D0B4B0">> = Digest = hash(Bytes),
    [{{erl_anno,Path,Sha,Api,Imports,[]},[erlang,lists],Tests}] = Captures = binary_to_term(Bytes),
    false = xml_live_term(Captures),
    Image = list_to_binary(Sha),
    ImageFile = list_to_binary(Path),
    Names = lists:sort([fa(F,A) || {F,A} <- Api]),
    ImportNames = lists:sort([iolist_to_binary([atom_to_binary(M),":",fa(F,A)]) || {M,F,A} <- Imports]),
    Cases = lists:sort([{erl_anno,F,length(Args),element(1,Result)}
                        || {direct,erl_anno,F,Args,Result} <- Tests]),
    4242 = length(Cases),
    19 = length(groups(Cases)),
    1870 = length([exception || {_,_,_,exception} <- Cases]),
    Entries = [begin
        {Total,Errors} = counts(erl_anno,F,A,Cases),
        #{mfa => fa(F,A),calls => Total,values => Total-Errors,exceptionStacks => Errors}
    end || {F,A} <- Api],
    Spec = #{prefix => "Annotations-",modules => 1,entries => 19,total => 4242,errors => 1870,
             refused => 2,kinds => #{<<"direct">> => 4242},helpers => [<<"erlang">>,<<"lists">>]},
    Modes = [begin
        Name = list_to_binary(Mode),
        #{<<"mode">> := Name,<<"results">> := 4242} = Validated = callback_mode(Run,Mode,Cases,Captures,Spec),
        Validated
    end || Mode <- ["Managed","Beam","Isolated"]],
    <<"226B0B4DEC466601980FDB3D74D946CAADFD4212689D9C35F7066B4E343C0D21">> =
        SuiteSource = hash(file(Run,"erl_anno_SUITE.erl")),
    <<"BD7EAC391A9DB81DA0F2160449B9F11D36849C4BF3DD9F949559760481796F4E">> =
        SuiteBeam = hash(file(Run,"erl_anno_SUITE.beam")),
    #{<<"suiteSourceSha256">> := SuiteSource,<<"suiteImageSha256">> := SuiteBeam,
      <<"captureSha256">> := Digest,<<"suiteCalls">> := 1462,<<"controls">> := 2780,
      <<"total">> := 4242,<<"errors">> := 1870,<<"cases">> := SuiteCases} =
        Details = json:decode(file(Run,"annotations.json")),
    [1,24,325,202,70,50,209,312,82,11,88,88] = [N || #{<<"calls">> := N} <- SuiteCases],
    Functions = [F || #{<<"name">> := F} <- SuiteCases],
    [<<"new">>,<<"is_anno">>,<<"generated">>,<<"end_location">>,<<"file">>,<<"line">>,
     <<"location">>,<<"record">>,<<"text">>,<<"bad">>,<<"parse_abstract">>,<<"mapfold_anno">>] = Functions,
    Connected = [annotation_suite(Run,Mode,Functions,Image) || Mode <- ["Managed","Beam"]],
    Runtime = "src/Otp/Managed/Erlang.Otp.Stdlib/ErlAnno/",
    #{otp => <<"29.2.1">>,erts => <<"17.1.4">>,sdk => <<"10.0.400">>,
      module => <<"erl_anno">>,mfaCount => 19,implementation => <<"handwritten">>,
      moduleSourceSha256 => hash(read(Runtime ++ "ErlAnnoModule.cs")),
      sourceFramesSha256 => hash(read(Runtime ++ "ErlAnnoSource.cs")),
      sourceSha256 => Source,beamSha256 => Image,inputSha256 => hash(Input),
      entries => Entries,modes => Modes,oracle => Details,connected => Connected}.

annotation_suite(Run,Mode,Functions,Image) ->
    Name = list_to_binary(Mode),
    #{<<"mode">> := Name,<<"ManagedOnly">> := false,<<"total">> := 12,<<"passed">> := 12,
      <<"images">> := Images,<<"owners">> := Owners,<<"cases">> := Cases} =
        json:decode(file(Run,"Annotation-Suite-" ++ Mode ++ ".json")),
    12 = length(Cases),
    Functions = [F || #{<<"Function">> := F,<<"Match">> := true,<<"actual">> := <<"{value,ok}">>} <- Cases],
    5 = length(Images),
    [<<"erl_anno_SUITE">>,<<"epp">>,<<"io_lib">>,<<"eval_bits">>,<<"erl_parse">>] = [begin
        Bytes = case Module of
            <<"erl_anno_SUITE">> -> file(Run,"erl_anno_SUITE.beam");
            _ -> read(<<"src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/",Module/binary,".beam">>)
        end,
        Sha = hash(Bytes),
        {ok,{_,[{imports,Calls}]}} = beam_lib:chunks(Bytes,[imports]),
        Dependencies = lists:usort([atom_to_binary(M) || {M,_,_} <- Calls]),
        Module
    end || #{<<"Name">> := Module,<<"Digest">> := Sha,<<"Dependencies">> := Dependencies} <- Images],
    10 = length(Owners),
    [#{<<"backend">> := Name,<<"InputSha256">> := Sha,<<"assemblies">> := Assemblies}] =
        [Row || #{<<"Module">> := <<"erl_anno">>} = Row <- Owners],
    case Mode of "Managed" -> true = Assemblies =/= []; "Beam" -> Sha = Image end,
    [<<"dict">>,<<"erl_bits">>,<<"erl_internal">>,<<"erlang">>,<<"lists">>,<<"maps">>,
     <<"proplists">>,<<"unicode">>,<<"unicode_util">>] =
        lists:sort([M || #{<<"Module">> := M,<<"backend">> := <<"Managed">>,<<"assemblies">> := [_|_]} <- Owners,
                         M =/= <<"erl_anno">>]),
    #{mode => Name,managedOnly => false,images => Images,functions => Functions,passed => 12}.
