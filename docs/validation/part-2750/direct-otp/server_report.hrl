%% Additional source-selected servers, callback filters and database APIs.
server_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"ServerModuleCount">> := 12, <<"ServerFunctionCount">> := 57,
      <<"ServerHelperCount">> := 30, <<"ServerModules">> := Descriptions} = json:decode(Manifest),
    Bytes = file(Run,"server.etf"),
    Captures = binary_to_term(Bytes),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    12 = length(Captures),
    57 = length(groups(Cases)),
    4360 = length(Cases),
    2594 = length([E || {_,_,_,exception = E} <- Cases]),
    Spec = #{prefix => "Server-", modules => 12, entries => 57, total => 4360, errors => 2594,
             refused => 33, kinds => #{<<"direct">> => 4144, <<"debugger">> => 42, <<"dtls">> => 12,
                <<"watcher">> => 5, <<"rollback">> => 6, <<"lifecycle">> => 3, <<"cache">> => 29,
                <<"request">> => 24, <<"exchange">> => 69, <<"duplicate">> => 8,
                <<"tcp_init">> => 1, <<"environment">> => 12, <<"unique">> => 1, <<"worker">> => 4},
             helpers => [<<"application">>,<<"calendar">>,<<"erlang">>,<<"erpc">>,<<"erts_internal">>,
                         <<"ets">>,<<"gen">>,<<"gen_event">>,<<"gen_server">>,<<"lists">>,<<"logger">>,
                         <<"logger_config">>,<<"maps">>,<<"megaco_misc_sup">>,<<"megaco_tcp_accept_sup">>,
                         <<"megaco_trans_sup">>,<<"net_kernel">>,<<"persistent_term">>,<<"proc_lib">>,
                         <<"proplists">>,<<"rpc">>,<<"supervisor">>,<<"sys">>,<<"timer">>]},
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- ["Managed","Beam","Isolated"]],
    Details = [server_module(Row,Captures,Cases) || Row <- Descriptions],
    30 = lists:sum([N || #{privateBodies := N} <- Details]),
    36 = Negative = binary_to_integer(string:trim(file(Run,"server-rejections.txt"))),
    #{moduleCount => length(Details), mfaCount => length(groups(Cases)), privateBodies => 30,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),
      modes => Modes, modules => Details, unavailableWorkers => server_rollbacks(Captures)}.

server_imports(M,Imports) ->
    Metadata = [{erlang,get_module_info,A} || A <- [1,2]],
    {Inline,Extra} = case M of
        dtls_connection_sup -> {[{erlang,error,1}],[{erlang,send,2},{maps,get,3}]};
        tls_dyn_connection_sup -> {[{erlang,error,1}],[{erlang,send,2},{maps,get,3},{erlang,tl,1}]};
        logger_filters -> {[{erlang,error,2}],[]};
        logger_handler_watcher -> {[],[{erlang,setelement,3}]};
        tftp_sup -> {[{erlang,error,1}],[]};
        _ -> {[],[]}
    end,
    [] = (Metadata ++ Inline) -- Imports,
    (Imports -- (Metadata ++ Inline)) ++ Extra.

server_module(#{<<"Functions">> := Public, <<"Closure">> := Graph} = Row,Captures,Cases) ->
    #{module := Name} = Report = linked_module(Row,Captures,Cases,server),
    All = Public ++ maps:get(<<"PrivateFunctions">>,Graph),
    Dynamic = [#{caller => Caller, targets => Edges}
               || #{<<"Mfa">> := Caller, <<"DynamicCalls">> := Edges} <- All],
    Dynamic = case Name of
        <<"ssl_client_session_cache_db">> -> [#{caller => <<"foldl/3">>,targets => [<<"Fun/2">>]}];
        _ -> []
    end,
    [] = maps:get(<<"InlineDeclarations">>,Graph,[]),
    Callbacks = maps:get(<<"CallbackEntries">>,Graph),
    Callbacks = case Name of
        <<"logger_handler_watcher">> ->
            [<<Name/binary,":",Target/binary>> || Target <- [<<"handle_call/3">>,
                <<"handle_cast/2">>,<<"handle_info/2">>,<<"init/1">>,<<"terminate/2">>]];
        <<"dbg_idb">> -> [];
        <<"logger_filters">> -> [];
        <<"ssl_client_session_cache_db">> -> [];
        <<"tftp_logger">> -> [];
        _ -> [<<Name/binary,":init/1">>]
    end,
    Report#{dynamicCalls => Dynamic, callbackEntries => Callbacks}.

%% A successful rollback is a startup failure on a deliberately missing
%% dynamic dependency. Preserve this boundary alongside ordinary calls.
server_rollbacks(Captures) ->
    Failures = [begin
        8 = length(Trace),
        [{Missing,Function,Values,[]},{supervisor,do_start_child_i,3,_},
         {supervisor,do_start_child,3,_},{supervisor,'-start_children/2-fun-0-',3,_},
         {supervisor,children_map,4,_},{supervisor,init_children,2,_},
         {gen_server,init_it,2,_},{gen_server,init_it,6,_}] = Trace,
        #{module => M, entry => fa(F,length(Args)), startedBeforeFailure => tl(Names),
          missingModule => Missing, missingEntry => fa(Function,length(Values)), stackFrames => length(Trace)}
    end || {{M,_,_,_,_,[]},_,Tests} <- Captures,
           {rollback,{_,Names},F,Args,{value,{error,{shutdown,
            {failed_to_start_child,_,{'EXIT',{undef,Trace}}}}}}} <- Tests],
    6 = length(Failures),
    Failures.

prefix_summary(Run) ->
    Bytes = file(Run,"prefix.etf"),
    {Digest,Rows} = binary_to_term(Bytes),
    Digest = hash(read("src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam")),
    Cases = rows(lists,Rows),
    441 = length(Cases),
    239 = length([exception || {_,_,_,exception} <- Cases]),
    Api = [{lists,prefix,2}] = groups(Cases),
    Modes = [list_mode(Run,Mode,"Prefix-",Api,Cases,Digest) || Mode <- ["Managed","Beam","Isolated"]],
    #{directCaptureSha256 => hash(Bytes), beamSha256 => Digest, modes => Modes}.

monitor_summary(Run) ->
    Bytes = file(Run,"monitor.etf"),
    {Digest,Rows} = binary_to_term(Bytes),
    Base = "src/Otp/Original/Foundation/Erlang.Otp.Kernel.Beam/Otp/",
    Digest = hash(read(Base ++ "ebin/net_kernel.beam")),
    Source = hash(read(Base ++ "src/net_kernel.erl")),
    29 = length(Rows),
    54 = lists:sum([length(Flags) || {Flags,Values,Previous,Added} <- Rows,
                       length(Flags) =:= length(Values), Previous+1 =:= Added]),
    Modes = [begin
        Strict = Mode =/= "Beam",
        Name = list_to_binary(Mode),
        #{<<"mode">> := Name, <<"module">> := <<"net_kernel">>, <<"function">> := <<"monitor_nodes">>,
          <<"arity">> := 1, <<"sequences">> := 29, <<"total">> := 54, <<"passed">> := 54,
          <<"ManagedOnly">> := Strict} = Result = json:decode(file(Run,"Monitor-" ++ Mode ++ ".json")),
        case Strict of
            true -> #{<<"backend">> := <<"Managed">>, <<"ManagedAssemblies">> := [_|_]} = Result;
            false -> #{<<"backend">> := <<"Beam">>, <<"InputSha256">> := Digest} = Result
        end,
        Result
    end || Mode <- ["Managed","Beam","Isolated"]],
    #{directCaptureSha256 => hash(Bytes), beamSha256 => Digest, sourceSha256 => Source, modes => Modes}.
