%% Exercise every public library MFA and verify the callback catalogue.
library_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"LibraryModuleCount">> := 11, <<"LibraryFunctionCount">> := 38,
      <<"LibraryHelperCount">> := 92, <<"LibraryModules">> := Descriptions} = json:decode(Manifest),
    Bytes = file(Run,"library.etf"),
    Captures = binary_to_term(Bytes),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    11 = length(Captures),
    38 = length(groups(Cases)),
    6257 = length(Cases),
    420 = length([E || {_,_,_,exception = E} <- Cases]),
    Spec = #{prefix => "Library-", modules => 11, entries => 38, total => 6257, errors => 420,
             refused => 27, kinds => #{<<"direct">> => 6231, <<"listener">> => 8, <<"environment">> => 10,
                <<"lifecycle">> => 1, <<"duplicate">> => 2, <<"request">> => 5},
             helpers => [<<"application">>,<<"cerl">>,<<"erl_anno">>,<<"erlang">>,<<"erts_internal">>,
                         <<"ets">>,<<"gen">>,<<"gen_event">>,<<"gen_server">>,<<"lists">>,
                         <<"logger">>,<<"logger_config">>,<<"maps">>,<<"math">>,<<"persistent_term">>,
                         <<"proc_lib">>,<<"proplists">>,<<"sets">>,<<"supervisor">>,<<"sys">>]},
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- ["Managed","Beam","Isolated"]],
    Details = [library_module(Row,Captures,Cases) || Row <- Descriptions],
    92 = lists:sum([N || #{privateBodies := N} <- Details]),
    27 = lists:sum([N || #{releaseCallbacks := N} <- Details]),
    48 = Negative = binary_to_integer(string:trim(file(Run,"library-rejections.txt"))),
    #{moduleCount => length(Details), mfaCount => length(groups(Cases)), privateBodies => 92,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),
      modes => Modes, modules => Details}.

library_imports(M,Imports) ->
    Metadata = [{erlang,get_module_info,A} || A <- [1,2]],
    {Inline,Extra} = case M of
        xmerl ->
            {[{erlang,exit,1}],[{erlang,hd,1}]};
        xmerl_validate ->
            {[{erlang,'=:=',2},{erlang,exit,1},{erlang,length,1},{erlang,throw,1}],
             [{erlang,setelement,3}]};
        xmerl_lib ->
            {[{erlang,'=:=',2},{erlang,'>=',2},{erlang,error,1}],
             [{erlang,'-',2},{erlang,setelement,3}]};
        xmerl_otpsgml -> {[],[{erlang,setelement,3}]};
        xmerl_uri -> {[{erlang,tuple_size,1}],[]};
        xmerl_xml_indent ->
            {[{erlang,'=:=',2},{erlang,error,1},{erlang,is_integer,1}],[]};
        xmerl_xpath_scan -> {[{erlang,exit,1}],[]};
        xmerl_ucs ->
            {[{erlang,'=:=',2},{erlang,'=/=',2},{erlang,'>=',2},
              {erlang,error,1},{erlang,exit,1}],[]};
        asn1ct_name -> {[{erlang,error,1},{erlang,exit,1}],[{erlang,send,2}]};
        rec_env -> {[{erlang,throw,1}],[{erlang,trunc,1}]};
        versions -> {[{erlang,error,1},{erlang,error,2}],[{erlang,tl,1}]};
        beam_call_types ->
            {[{erlang,'=:=',2},{erlang,abs,1},{erlang,'bsr',2},{erlang,error,1}],
             [{erlang,is_boolean,1},{erlang,setelement,3}]};
        beam_ssa ->
            {[{erlang,'=:=',2},{erlang,error,1}],
             [{erlang,'not',1},{erlang,setelement,3},{maps,get,3},{maps,put,3}]};
        beam_ssa_ss ->
            {[{erlang,error,1},{erlang,throw,1}],[{maps,get,3}]};
        beam_dict ->
            {[{erlang,'=:=',2},{erlang,error,1}],[{erlang,setelement,3}]};
        beam_types ->
            {[{erlang,'=/=',2},{erlang,'=:=',2},{erlang,error,1},{erlang,map_size,1},{maps,from_list,1}],
             [{erlang,'<',2},{erlang,'=<',2},{erlang,'bnot',1},{erlang,setelement,3},{erlang,tl,1}]};
        graph ->
            {[{erlang,'=:=',2},{erlang,'=/=',2},{erlang,error,1},{erlang,raise,3},{erlang,throw,1}],
             [{erlang,setelement,3},{maps,get,3}]};
        prettypr ->
            {[{erlang,'=:=',2},{erlang,error,1},{erlang,exit,1},{erlang,throw,1}],[]};
        asn1ct_eval_ext ->
            {[{erlang,error,1},{erts_internal,mc_iterator,1},{erts_internal,mc_refill,1},{maps,from_list,1}],[]};
        beam_bounds -> {[{erlang,'<',2},{erlang,'=:=',2},{erlang,'>=',2}],[]};
        core_lib -> {[{erlang,'=:=',2}],[]};
        eunit_striptests -> {[{erlang,error,1}],[{erlang,'not',1}]};
        inets_sup -> {[{erlang,'=:=',2},{erlang,error,1}],[]};
        reltool_fgraph -> {[],[{erlang,'-',2},{erlang,'/',2},{erlang,'+',2},{erlang,setelement,3}]};
        X when X =:= xmerl_sax_simple_dom; X =:= xmerl_sax_old_dom ->
            {[{erlang,throw,1}],[{erlang,setelement,3}]};
        _ -> {[],[]}
    end,
    [] = (Metadata ++ Inline) -- Imports,
    (Imports -- (Metadata ++ Inline)) ++ Extra.

library_module(#{<<"Functions">> := Public, <<"Closure">> := Graph, <<"Input">> := Input} = Row,Captures,Cases) ->
    #{module := Name} = Report = linked_module(Row,Captures,Cases,library),
    All = Public ++ maps:get(<<"PrivateFunctions">>,Graph),
    Dynamic = lists:sort(lists:append([Edges || #{<<"DynamicCalls">> := Edges} <- All])),
    Dynamic = case Name of
        <<"reltool_fgraph">> -> [<<"Fun/1">>,<<"Fun/1">>,<<"Fun/2">>,<<"Fun/2">>];
        _ -> []
    end,
    Inline = maps:get(<<"InlineDeclarations">>,Graph,[]),
    Inline = case Name of
        <<"beam_bounds">> -> [<<"expand/1">>,<<"inf_add/2">>,<<"inf_bsl/2">>,<<"inf_ge/2">>,
                              <<"inf_gt/2">>,<<"inf_le/2">>,<<"inf_lt/2">>,<<"inf_neg/1">>,<<"upper_bit/1">>];
        <<"reltool_fgraph">> -> [<<"composition/2">>];
        <<"sys_core_fold_lists">> -> [<<"function_clause/2">>,<<"match_fail/2">>];
        <<"core_lib">> -> [<<"vu_clauses/2">>,<<"vu_expr_list/2">>,<<"vu_pattern_list/2">>];
        _ -> []
    end,
    Callbacks = maps:get(<<"CallbackEntries">>,Graph),
    Callbacks = case Name of
        <<"dtls_listener_sup">> -> [<<"dtls_listener_sup:init/1">>];
        <<"inets_sup">> -> [<<"inets_sup:init/1">>];
        _ -> []
    end,
    Sites = length(maps:get(<<"Callbacks">>,Input,[])),
    Sites = case Name of
        <<"core_lib">> -> 16;
        <<"eunit_autoexport">> -> 1;
        <<"eunit_striptests">> -> 2;
        <<"reltool_fgraph">> -> 7;
        <<"xmerl_sax_old_dom">> -> 1;
        _ -> 0
    end,
    true = lists:all(fun(#{values := N}) -> N > 0 end,maps:get(entries,Report)),
    Report#{callbackEntries => Callbacks, releaseCallbacks => Sites, dynamicCalls => Dynamic,
            inlineDeclarations => Inline, directDependencies => maps:get(<<"RequiredModules">>,Graph)}.

tails_summary(Run) ->
    Bytes = file(Run,"tails.etf"),
    {Digest,Rows} = binary_to_term(Bytes),
    Digest = hash(read("src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam")),
    Cases = rows(lists,Rows),
    616 = length(Cases),
    508 = length([exception || {_,_,_,exception} <- Cases]),
    Api = [{lists,foreach,2},{lists,suffix,2}] = groups(Cases),
    Modes = [list_mode(Run,Mode,"Tails-",Api,Cases,Digest) || Mode <- ["Managed","Beam","Isolated"]],
    #{directCaptureSha256 => hash(Bytes), beamSha256 => Digest, modes => Modes}.
