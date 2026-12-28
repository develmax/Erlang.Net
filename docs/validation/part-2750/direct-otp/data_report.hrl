%% Pin every source role, transformed callback and release identity.
data_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"DataModuleCount">> := 12, <<"DataFunctionCount">> := 118,
      <<"DataHelperCount">> := 180, <<"DataModules">> := [Reader|All]} = json:decode(Manifest),
    Descriptions = [Row || #{<<"Input">> := #{<<"Module">> := M}} = Row <- All,
                           M =/= <<"xmerl">>, M =/= <<"xmerl_validate">>],
    9 = length(Descriptions),
    Bytes = file(Run,"data.etf"),
    Captures = binary_to_term(Bytes),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    9 = length(Captures),
    105 = length(groups(Cases)),
    10369 = length(Cases),
    1713 = length([exception || {_,_,_,exception} <- Cases]),
    21 = lists:sum([length(Deps) || {_,Deps,_} <- Captures]),
    Spec = #{prefix => "Data-", modules => 9, entries => 105, total => 10369, errors => 1713,
             refused => 21, kinds => #{<<"direct">> => 10338,<<"xml_transform">> => 13,<<"xml_stream">> => 18},
             helpers => [<<"erlang">>,<<"error_logger">>,<<"ets">>,<<"lists">>,
                         <<"logger">>,<<"logger_config">>,<<"persistent_term">>,<<"string">>,
                         <<"unicode">>,<<"unicode_util">>]},
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- ["Managed","Beam","Isolated"]],
    Details = [data_module(Row,Captures,Cases) || Row <- Descriptions],
    92 = lists:sum([N || #{privateBodies := N} <- Details]),
    14 = lists:sum([N || #{releaseCallbacks := N} <- Details]),
    97 = Negative = binary_to_integer(string:trim(file(Run,"data-rejections.txt"))),
    #{moduleCount => length(Details), mfaCount => length(groups(Cases)), privateBodies => 92,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),modes => Modes,
      modules => Details,reader => fread_summary(Run,Reader)}.

data_module(#{<<"Functions">> := Public, <<"Closure">> := Graph, <<"Input">> := Input} = Row,Captures,Cases) ->
    #{module := Name} = Report = linked_module(Row,Captures,Cases,library),
    M = binary_to_atom(Name),
    [Tests] = [T || {{Mod,_,_,_,_,[]},_,T} <- Captures, Mod =:= M],
    true = lists:all(fun({Kind,Owner,_,_,_}) ->
        Owner =:= M andalso (Kind =:= direct orelse
            (M =:= xmerl_lib andalso (Kind =:= xml_transform orelse Kind =:= xml_stream)))
    end,Tests),
    case M of
        xmerl_ucs ->
            3275 = length(Tests),
            969 = length([error || {_,_,_,_,{exception,_,_,_}} <- Tests]);
        _ ->
            Keys = [{Kind,F,Args} || {Kind,_,F,Args,_} <- Tests],
            Keys = lists:uniq(Keys)
    end,
    Bodies = Public ++ maps:get(<<"PrivateFunctions">>,Graph),
    Dynamic = lists:sort(lists:append([Edges || #{<<"DynamicCalls">> := Edges} <- Bodies])),
    Callbacks = maps:get(<<"Callbacks">>,Input,[]),
    Sites = length(Callbacks),
    {Sites,Dynamic} = case M of
        xmerl_ucs -> {11,[<<"Fun/1">>]};
        xmerl_lib -> {3,[<<"AFun/1">>,<<"AFun/2">>,<<"AFun/2">>,<<"F/1">>,
                         <<"Fun/1">>,<<"Fun/2">>,<<"Fun/2">>,<<"P/1">>]};
        _ -> {0,[]}
    end,
    true = lists:all(fun(#{values := N}) -> N > 0 end,maps:get(entries,Report)),
    Report#{callbackEntries => Callbacks, releaseCallbacks => Sites, dynamicCalls => Dynamic,
            directDependencies => maps:get(<<"RequiredModules">>,Graph)}.
