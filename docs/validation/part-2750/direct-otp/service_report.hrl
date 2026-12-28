%% Compare each public and private source body with the selected owner,
%% the pinned release imports, and a fresh independent oracle capture.
service_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"ServiceModuleCount">> := 13, <<"ServiceFunctionCount">> := 81,
      <<"ServiceHelperCount">> := 15, <<"ServiceModules">> := Descriptions} = json:decode(Manifest),
    Bytes = file(Run,"service.etf"),
    Captures = binary_to_term(Bytes),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    13 = length(Captures),
    81 = length(groups(Cases)),
    5141 = length(Cases),
    2079 = length([E || {_,_,_,exception = E} <- Cases]),
    Spec = #{prefix => "Service-", modules => 13, entries => 81, total => 5141, errors => 2079,
             refused => 30, kinds => #{<<"direct">> => 4128, <<"config">> => 867, <<"ordered">> => 3,
                <<"alarms">> => 28, <<"transport">> => 3, <<"lifecycle">> => 8,
                <<"request">> => 47, <<"exchange">> => 47, <<"duplicate">> => 10},
             helpers => [<<"ct_master_status">>,<<"diameter_transport_sup">>,<<"erlang">>,
                         <<"error_logger">>,<<"erts_internal">>,<<"ets">>,<<"gb_trees">>,<<"gen">>,
                         <<"gen_event">>,<<"gen_server">>,<<"lists">>,<<"logger">>,<<"maps">>,
                         <<"megaco_config_misc">>,<<"persistent_term">>,<<"proc_lib">>,<<"proplists">>,
                         <<"supervisor">>,<<"sys">>,<<"timer">>]},
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- ["Managed","Beam","Isolated"]],
    Details = [service_module(Row,Captures,Cases) || Row <- Descriptions],
    15 = lists:sum([N || #{privateBodies := N} <- Details]),
    32 = Negative = binary_to_integer(string:trim(file(Run,"service-rejections.txt"))),
    #{moduleCount => length(Details), mfaCount => length(groups(Cases)), privateBodies => 15,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),
      modes => Modes, modules => Details}.

%% The record update is an instruction in OTP. The C# target dispatches
%% setelement/3 through erlang. The comparison and error branches are
%% source operations represented directly in C#.
service_imports(M,Imports) ->
    Metadata = [{erlang,get_module_info,A} || A <- [1,2]],
    {Inline,Extra} = case M of
        logger_config -> {[{erlang,error,1},{erlang,'>=',2}],[]};
        megaco_timer -> {[{erlang,error,1}],[{erlang,setelement,3}]};
        _ -> {[],[]}
    end,
    [] = (Metadata ++ Inline) -- Imports,
    (Imports -- (Metadata ++ Inline)) ++ Extra.

service_module(#{<<"Functions">> := Public, <<"Closure">> := Graph} = Row,Captures,Cases) ->
    #{module := Name} = Report = linked_module(Row,Captures,Cases,service),
    All = Public ++ maps:get(<<"PrivateFunctions">>,Graph),
    Dynamic = [#{caller => Caller, targets => Edges}
               || #{<<"Mfa">> := Caller, <<"DynamicCalls">> := Edges} <- All],
    EventApi = [<<"handle_call/2">>,<<"handle_event/2">>,<<"handle_info/2">>,<<"init/1">>,<<"terminate/2">>],
    Dynamic = case Name of
        <<"alarm_handler">> ->
            [#{caller => F, targets => [<<"Module:",Target/binary>> || Target <- EventApi]}
             || F <- [<<"add_alarm_handler/1">>,<<"add_alarm_handler/2">>]];
        _ -> []
    end,
    Inline = maps:get(<<"InlineDeclarations">>,Graph,[]),
    Inline = case Name of
        <<"logger_config">> -> [<<"get_primary_level/0">>,<<"level_to_int/1">>];
        _ -> []
    end,
    Callbacks = maps:get(<<"CallbackEntries">>,Graph),
    Callbacks = case Name of
        <<"alarm_handler">> -> [<<Name/binary,":",Target/binary>> || Target <- EventApi];
        <<"et">> -> [];
        <<"logger_config">> -> [];
        <<"megaco_timer">> -> [];
        <<"ssl_server_session_cache_db">> -> [];
        _ -> [<<Name/binary,":init/1">>]
    end,
    Report#{dynamicCalls => Dynamic, callbackEntries => Callbacks, inlineDeclarations => Inline}.

%% Keep dependency-only calls outside the generated module and MFA counts.
keys_summary(Run) ->
    Bytes = file(Run,"keys.etf"),
    {Digest,Rows} = binary_to_term(Bytes),
    Digest = hash(read("src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam")),
    Cases = rows(lists,Rows),
    2464 = length(Cases),
    1780 = length([exception || {_,_,_,exception} <- Cases]),
    Api = [{lists,keydelete,3},{lists,keyreplace,4},{lists,keystore,4},{lists,keytake,3}],
    Api = groups(Cases),
    Modes = [list_mode(Run,Mode,"Keys-",Api,Cases,Digest) || Mode <- ["Managed","Beam","Isolated"]],
    #{directCaptureSha256 => hash(Bytes), beamSha256 => Digest, modes => Modes}.

list_mode(Run,Mode,Prefix,Api,Cases,Digest) ->
    Total = length(Cases),
    Errors = length([exception || {_,_,_,exception} <- Cases]),
    Strict = Mode =/= "Beam",
    ModeName = list_to_binary(Mode),
    #{<<"mode">> := ModeName, <<"total">> := Total, <<"passed">> := Total, <<"results">> := Total,
      <<"exceptions">> := Errors, <<"traces">> := Errors, <<"ManagedOnly">> := Strict,
      <<"entries">> := Entries, <<"failures">> := []} =
        Report = json:decode(file(Run,Prefix ++ Mode ++ ".json")),
    case Strict of
        true -> #{<<"backend">> := <<"Managed">>, <<"ManagedAssemblies">> := [_|_]} = Report;
        false -> #{<<"backend">> := <<"Beam">>, <<"InputSha256">> := Digest} = Report
    end,
    true = length(Api) =:= length(Entries),
    lists:foreach(fun({lists,F,A}) ->
        {N,E} = counts(lists,F,A,Cases),
        Name = atom_to_binary(F),
        [#{<<"total">> := N, <<"passed">> := N, <<"results">> := N,
           <<"exceptions">> := E, <<"traces">> := E}] =
            [Entry || #{<<"function">> := Key} = Entry <- Entries, Key =:= Name]
    end,Api),
    maps:remove(<<"failures">>,Report).
