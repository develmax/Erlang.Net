%% Cross-check selected owners, source graph and all three replay modes.
manager_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"ManagerModuleCount">> := 14, <<"ManagerFunctionCount">> := 47,
      <<"ManagerHelperCount">> := 13, <<"ManagerModules">> := Descriptions} = json:decode(Manifest),
    Bytes = file(Run,"manager.etf"),
    Captures = binary_to_term(Bytes),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    14 = length(Captures),
    47 = length(groups(Cases)),
    1238 = length(Cases),
    454 = length([E || {_,_,_,exception = E} <- Cases]),
    Spec = #{prefix => "Manager-", modules => 14, entries => 47, total => 1238, errors => 454,
             refused => 17, kinds => #{<<"direct">> => 1185, <<"counters">> => 20, <<"dictionary">> => 16,
                <<"services">> => 1, <<"rollback">> => 2, <<"lifecycle">> => 2, <<"environment">> => 6,
                <<"duplicate">> => 4, <<"missing_counter">> => 2},
             helpers => [<<"application">>,<<"erlang">>,<<"error_logger">>,<<"erts_internal">>,<<"ets">>,
                         <<"gen">>,<<"gen_event">>,<<"gen_server">>,<<"lists">>,<<"logger">>,<<"logger_config">>,
                         <<"maps">>,<<"mnesia_kernel_sup">>,<<"persistent_term">>,<<"proc_lib">>,<<"ssl_admin_sup">>,
                         <<"supervisor">>,<<"sys">>,<<"tftp_sup">>,<<"timer">>]},
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- ["Managed","Beam","Isolated"]],
    Details = [manager_module(Row,Captures,Cases) || Row <- Descriptions],
    13 = lists:sum([N || #{privateBodies := N} <- Details]),
    30 = Negative = binary_to_integer(string:trim(file(Run,"manager-rejections.txt"))),
    #{moduleCount => length(Details), mfaCount => length(groups(Cases)), privateBodies => 13,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),
      modes => Modes, modules => Details, unavailableWorkers => manager_rollbacks(Captures)}.

manager_imports(M,Imports) ->
    Metadata = [{erlang,get_module_info,A} || A <- [1,2]],
    {Inline,Extra} = case M of
        asn1ct_table -> {[{erlang,error,1},{erlang,'=/=',2}],[{erlang,'not',1}]};
        megaco_stats -> {[{erlang,error,1},{erlang,raise,3}],[]};
        random -> {[],[{erlang,'/',2},{erlang,'-',2}]};
        wxDataObject -> {[{erlang,error,1}],[]};
        _ -> {[],[]}
    end,
    [] = (Metadata ++ Inline) -- Imports,
    (Imports -- (Metadata ++ Inline)) ++ Extra.

manager_module(#{<<"Functions">> := Public, <<"Closure">> := Graph} = Row,Captures,Cases) ->
    #{module := Name} = Report = linked_module(Row,Captures,Cases,manager),
    All = Public ++ maps:get(<<"PrivateFunctions">>,Graph),
    [] = [Edges || #{<<"DynamicCalls">> := Edges} <- All],
    [] = maps:get(<<"InlineDeclarations">>,Graph,[]),
    Callbacks = maps:get(<<"CallbackEntries">>,Graph),
    Callbacks = case Name of
        <<"diameter_misc_sup">> -> [<<"diameter_misc_sup:init/1">>];
        <<"mnesia_checkpoint_sup">> -> [<<"mnesia_checkpoint_sup:init/1">>];
        <<"ssl_dist_admin_sup">> -> [<<"ssl_dist_admin_sup:init/1">>];
        _ -> []
    end,
    case Name of
        <<"wxDataObject">> ->
            [#{mfa := <<"parent_class/1">>,values := 0,exceptionStacks := 19}] = maps:get(entries,Report);
        <<"diameter_misc_sup">> ->
            [#{<<"SourceCalls">> := Edges}] = [X || #{<<"Mfa">> := <<"init/1">>} = X <- Public],
            true = lists:member(<<"diameter_misc_sup:spec/1">>,Edges);
        _ -> true = lists:all(fun(#{values := N}) -> N > 0 end,maps:get(entries,Report))
    end,
    Report#{callbackEntries => Callbacks}.

manager_rollbacks(Captures) ->
    Failures = [begin
        [{Missing,Action,Values,[]},{supervisor,do_start_child_i,3,_},
         {supervisor,do_start_child,3,_},{supervisor,'-start_children/2-fun-0-',3,_},
         {supervisor,children_map,4,_},{supervisor,init_children,2,_},
         {gen_server,init_it,2,_},{gen_server,init_it,6,_}] = Trace,
        #{module => M, entry => fa(F,length(Args)), missingModule => Missing,
          missingEntry => fa(Action,length(Values)), stackFrames => length(Trace)}
    end || {{M,_,_,_,_,[]},_,Tests} <- Captures,
           {Kind,_,F,Args,{value,{error,{shutdown,
            {failed_to_start_child,_,{'EXIT',{undef,Trace}}}}}}} <- Tests,
           Kind =:= rollback orelse Kind =:= services],
    [diameter_sync,ssl_pem_cache,tftp] = lists:sort([M || #{missingModule := M} <- Failures]),
    Failures.
