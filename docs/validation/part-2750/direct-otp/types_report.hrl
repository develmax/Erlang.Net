%% Verify the release export table, local function aliases and all replay terms.
types_summary(Run,Manifest) ->
    #{<<"Format">> := 10,<<"CompilerModuleCount">> := 10,<<"CompilerFunctionCount">> := 224,
      <<"CompilerHelperCount">> := 359,<<"CompilerModules">> := All} = json:decode(Manifest),
    [Row] = [M || #{<<"Input">> := #{<<"Module">> := <<"beam_types">>}} = M <- All],
    #{<<"Input">> := #{<<"ExpandedLookup">> := <<"get_tuple_element/2">>,
                          <<"Folded">> := Folded, <<"Callbacks">> := Callbacks}} = Row,
    8 = length(Folded),
    6 = length([Alias || #{<<"ClauseName">> := Alias} <- Callbacks]),
    Bytes = file(Run,"types.etf"),
    Captures = binary_to_term(Bytes),
    [{{beam_types,_,_,_,_,[]},[erlang,erts_internal,lists,maps,ordsets],Tests}] = Captures,
    Cases = lists:sort([{beam_types,F,length(Args),element(1,Result)}
                        || {direct,beam_types,F,Args,Result} <- Tests]),
    28 = length(groups(Cases)),
    3924 = length(Cases),
    267 = length([exception || {_,_,_,exception} <- Cases]),
    Keys = [{F,Args} || {direct,beam_types,F,Args,_} <- Tests],
    Keys = lists:uniq(Keys),
    71 = length([ok || {direct,beam_types,convert_ext,_,{exception,error,function_clause,
                  [{beam_types,do_convert_ext,[Fun,_,_],_}|_]}} <- Tests,is_function(Fun,1)]),
    Spec = #{prefix => "Types-",modules => 1,entries => 28,total => 3924,errors => 267,
             refused => 5,kinds => #{<<"direct">> => 3924},
             helpers => [<<"erlang">>,<<"erts_internal">>,<<"lists">>,<<"maps">>,<<"ordsets">>]},
    Profiles = ["Managed","Beam","Isolated"],
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- Profiles],
    Orders = [types_order(Run,Mode) || Mode <- Profiles],
    #{privateBodies := 93,releaseCallbacks := 10} = Summary = compiler_module(Row,Captures,Cases),
    175 = Negative = binary_to_integer(string:trim(file(Run,"compiler-rejections.txt"))),
    #{moduleCount => 1,mfaCount => 28,privateBodies => 93,directCaptureSha256 => hash(Bytes),
      negativeGeneratorCases => Negative,modes => Modes,modules => [Summary],atomOrderChecks => Orders}.

types_order(Run,Mode) ->
    Seeded = file(Run,"Types-" ++ Mode ++ ".json"),
    #{<<"typeAtomOrder">> := [<<"f">>,<<"g">>] = Order} = json:decode(Seeded),
    Row = #{mode => list_to_binary(Mode),initialAtomOrder => Order,exactReportSha256 => hash(Seeded)},
    case file:read_file(filename:join(Run,"Types-Ambient-" ++ Mode ++ ".json")) of
        {error,enoent} -> Row;
        {ok,Bytes} ->
            #{<<"typeAtomOrder">> := null,<<"total">> := 3924,<<"results">> := 3924,<<"passed">> := Passed,
              <<"exceptions">> := 267,<<"traces">> := Traces,<<"failures">> := Failures} = json:decode(Bytes),
            true = Passed + length(Failures) =:= 3924 andalso Traces + length(Failures) =:= 267,
            true = length(Failures) =< 1,
            true = lists:all(fun(#{<<"Module">> := <<"beam_types">>, <<"Function">> := <<"limit_depth">>}) ->
                                 true end,Failures),
            Row#{ambient => #{exact => Passed,total => 3924,failures => Failures,reportSha256 => hash(Bytes)}}
    end.
