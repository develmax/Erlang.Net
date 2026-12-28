%% These modules use actual named ETS lookups and an application callback.
%% Keep the dynamic reporter separate from the static call graph.
control_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"ControlModuleCount">> := 4, <<"ControlFunctionCount">> := 19,
      <<"ControlHelperCount">> := 11, <<"ControlModules">> := Descriptions} = json:decode(Manifest),
    Bytes = file(Run,"control.etf"),
    Captures = binary_to_term(Bytes),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    19 = length(groups(Cases)),
    6810 = length(Cases),
    Spec = #{prefix => "Control-", modules => 4, entries => 19, total => 6810, errors => 141,
             refused => 3, kinds => #{<<"direct">> => 6234, <<"report">> => 570,
                <<"duplicate">> => 3, <<"lifecycle">> => 3},
             helpers => [<<"erlang">>,<<"erts_internal">>,<<"ets">>,<<"ftp_sup">>,
                         <<"gen">>,<<"gen_server">>,<<"lists">>,<<"maps">>,<<"proc_lib">>,
                         <<"supervisor">>,<<"sys">>]},
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- ["Managed","Beam","Isolated"]],
    Details = [control_module(Row,Captures,Cases) || Row <- Descriptions],
    11 = lists:sum([N || #{privateBodies := N} <- Details]),
    27 = Negative = binary_to_integer(string:trim(file(Run,"control-rejections.txt"))),
    #{moduleCount => length(Details), mfaCount => length(groups(Cases)), privateBodies => 11,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),
      modes => Modes, modules => Details}.

control_module(#{<<"Functions">> := Public, <<"Closure">> := Graph} = Row,Captures,Cases) ->
    #{module := Name} = Report = linked_module(Row,Captures,Cases),
    All = Public ++ maps:get(<<"PrivateFunctions">>,Graph),
    Dynamic = [#{caller => Caller, targets => Edges}
               || #{<<"Mfa">> := Caller, <<"DynamicCalls">> := Edges} <- All],
    Dynamic = case Name of
        <<"snmpa_error">> -> [#{caller => <<"report_err/3">>, targets => [<<"Mod:Func/2">>]}];
        _ -> []
    end,
    Report#{dynamicCalls => Dynamic}.
