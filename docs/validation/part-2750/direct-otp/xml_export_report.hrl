%% Pin the complete exporter, validator and every real XML dependency
%% exercised by the two modules. Test-only callbacks have no OTP identity.
xml_export_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"DataModuleCount">> := 12, <<"DataFunctionCount">> := 118,
      <<"DataHelperCount">> := 180, <<"DataModules">> := Data, <<"Modules">> := Leaf} =
        json:decode(Manifest),
    Bytes = file(Run,"xml-export.etf"),
    Digest = hash(Bytes),
    <<"149CE5DBE6AD365BDCC64662DC8249CE0498227EA8EDEDBD5C2566B8174140A1">> = Digest,
    Captures = binary_to_term(Bytes),
    false = xml_live_term(Captures),
    [xmerl,xmerl_validate,xmerl_html,xmerl_otpsgml,xmerl_sgml,xmerl_xml,xmerl_xml_indent,
     xmerl_lib,xmerl_ucs,xmerl_text] = [M || {{M,_,_,_,_,[]},_,_} <- Captures],
    10 = length(Captures),
    [{{xmerl,_,_,_,_,[]},[erlang,lists,xmerl_lib],Exports},
     {{xmerl_validate,_,_,_,_,[]},[erlang,ets,lists,xmerl_lib],Validations}|_] = Captures,
    1328 = length(Exports),
    1407 = length(Validations),
    1395 = length([rules || {xml_rules,{xmerl_validate,_},validate,_,{value,_}} <- Validations]),
    12 = length([reader || {xml_entity,{xmerl_validate,_},validate,_,{value,_}} <- Validations]),
    392 = length([element || {_,_,_,_,{value,E}} <- Validations,
                            is_tuple(E),element(1,E) =:= xmlElement]),
    3 = length([stack || {_,_,_,_,{value,{'EXIT',{_,[{_,_,_,_}|_]}}}} <- Validations]),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    118 = length(groups(Cases)),
    2842 = length(Cases),
    349 = length([exception || {xmerl,_,_,exception} <- Cases]),
    22 = lists:sum([length(Deps) || {_,Deps,_} <- Captures]),
    Spec = #{prefix => "Xml-Export-", modules => 10, entries => 118, total => 2842, errors => 349,
             refused => 22, kinds => #{<<"direct">> => 1432,<<"xml_transform">> => 3,
                                      <<"xml_rules">> => 1395,<<"xml_entity">> => 12},
             helpers => [<<"erlang">>,<<"error_logger">>,<<"ets">>,<<"lists">>,
                         <<"logger">>,<<"logger_config">>,<<"persistent_term">>]},
    Modes = [begin
        Name = list_to_binary(Mode),
        #{<<"mode">> := Name, <<"results">> := 2842} = Result = callback_mode(Run,Mode,Cases,Captures,Spec),
        Result
    end || Mode <- ["Managed","Beam","Isolated"]],
    Details = [begin
        [Row] = [R || #{<<"Input">> := #{<<"Module">> := Key}} = R <- Data ++ Leaf,
                       Key =:= atom_to_binary(M)],
        xml_export_module(M,Row,Captures,Cases)
    end || {{M,_,_,_,_,[]},_,_} <- Captures],
    [#{privateBodies := 12,releaseCallbacks := 0},#{privateBodies := 42,releaseCallbacks := 10}|_] = Details,
    97 = Negative = binary_to_integer(string:trim(file(Run,"data-rejections.txt"))),
    #{moduleCount => 10,mfaCount => 118,newMfas => 11,xmlCalls => 2735,dependencyCalls => 107,
      exporterCalls => 1328,validatorCalls => 1407,validatedElements => 392,caughtStacksAsData => 3,
      entityReadCases => 12,privateBodies => 54,negativeGeneratorCases => Negative,
      directCaptureSha256 => Digest,modes => Modes,modules => Details}.

xml_export_module(xmerl_text,Row,Captures,Cases) ->
    #{<<"Input">> := #{<<"Sha256">> := Source, <<"ImageSha256">> := Image},
      <<"Generated">> := File, <<"GeneratedSha256">> := Generated, <<"Functions">> := Functions} = Row,
    [{{xmerl_text,_,Digest,Api,Imports,[]},[],_}] =
        [Entry || {{xmerl_text,_,_,_,_,[]},_,_} = Entry <- Captures],
    Image = list_to_binary(Digest),
    Generated = hash(read(File)),
    Expected = lists:sort([fa(F,A) || {F,A} <- Api]),
    Expected = lists:sort([Entry || #{<<"Mfa">> := Entry, <<"RegistryCalls">> := []} <- Functions]),
    Entries = [begin
        {Total,0} = counts(xmerl_text,F,A,Cases),
        #{mfa => fa(F,A),calls => Total,values => Total,exceptionStacks => 0}
    end || {F,A} <- Api],
    #{module => <<"xmerl_text">>,sourceSha256 => Source,beamSha256 => Image,
      generatedSha256 => Generated,originalImportCount => length(Imports),entries => Entries};
xml_export_module(M,#{<<"Functions">> := Public, <<"Closure">> := Graph, <<"Input">> := Input} = Row,Captures,Cases) ->
    Report = linked_module(Row,Captures,Cases,library),
    Bodies = Public ++ maps:get(<<"PrivateFunctions">>,Graph),
    Dynamic = lists:sort(lists:append([Edges || #{<<"DynamicCalls">> := Edges} <- Bodies])),
    Callbacks = maps:get(<<"Callbacks">>,Input,[]),
    Sites = length(Callbacks),
    {Sites,Dynamic} = case M of
        xmerl -> {0,[<<"M:#xml-inheritance#/0">>,<<"M:F/1">>,<<"M:F/4">>,<<"M:F/5">>]};
        xmerl_validate -> {10,[<<"F/3">>,<<"Fun/3">>,<<"NameListFun/3">>,<<"NoDuplicatesFun/3">>,<<"Read/3">>]};
        xmerl_ucs -> {11,[<<"Fun/1">>]};
        xmerl_lib -> {3,[<<"AFun/1">>,<<"AFun/2">>,<<"AFun/2">>,<<"F/1">>,
                         <<"Fun/1">>,<<"Fun/2">>,<<"Fun/2">>,<<"P/1">>]};
        _ -> {0,[]}
    end,
    Report#{callbackEntries => Callbacks,releaseCallbacks => Sites,dynamicCalls => Dynamic,
            directDependencies => maps:get(<<"RequiredModules">>,Graph)}.

xml_live_term(T) when is_function(T);is_pid(T);is_reference(T);is_port(T) -> true;
xml_live_term(T) when is_tuple(T) -> xml_live_term(tuple_to_list(T));
xml_live_term([H|T]) -> xml_live_term(H) orelse xml_live_term(T);
xml_live_term(M) when is_map(M) -> xml_live_term(maps:to_list(M));
xml_live_term(_) -> false.
