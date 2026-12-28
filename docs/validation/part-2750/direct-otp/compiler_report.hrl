%% Compare all direct compiler utility calls and the release MFA graph.
compiler_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"CompilerModuleCount">> := 10, <<"CompilerFunctionCount">> := 224,
      <<"CompilerHelperCount">> := 359, <<"CompilerModules">> := All} = json:decode(Manifest),
    Descriptions = [M || #{<<"Input">> := #{<<"Module">> := N}} = M <- All, N =:= <<"graph">> orelse N =:= <<"prettypr">>],
    2 = length(Descriptions),
    Bytes = file(Run,"compiler.etf"),
    Captures = binary_to_term(Bytes),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    2 = length(Captures),
    83 = length(groups(Cases)),
    3297 = length(Cases),
    631 = length([exception || {_,_,_,exception} <- Cases]),
    Spec = #{prefix => "Compiler-", modules => 2, entries => 83, total => 3297, errors => 631,
             refused => 8, kinds => #{<<"direct">> => 3283, <<"graph_fold">> => 14},
             helpers => [<<"erlang">>,<<"lists">>,<<"maps">>,<<"ordsets">>,<<"queue">>,<<"sets">>]},
    Names = ["Managed","Beam","Isolated"],
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- Names],
    Orders = [compiler_order(Run,Name) || Name <- Names],
    Details = [compiler_module(Row,Captures,Cases) || Row <- Descriptions],
    80 = lists:sum([N || #{privateBodies := N} <- Details]),
    24 = lists:sum([N || #{releaseCallbacks := N} <- Details]),
    175 = Negative = binary_to_integer(string:trim(file(Run,"compiler-rejections.txt"))),
    #{moduleCount => length(Details), mfaCount => length(groups(Cases)), privateBodies => 80,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),
      modes => Modes, modules => Details, atomOrderChecks => Orders}.

compiler_order(Run,Mode) ->
    Seeded = file(Run,"Compiler-" ++ Mode ++ ".json"),
    #{<<"graphAtomOrder">> := [<<"c">>,<<"b">>,<<"a">>,<<"d">>,<<"e">>] = Order} = json:decode(Seeded),
    Row = #{mode => list_to_binary(Mode),initialAtomOrder => Order,
            exactReportSha256 => hash(Seeded)},
    Path = filename:join(Run,"Compiler-Ambient-" ++ Mode ++ ".json"),
    case file:read_file(Path) of
        {error,enoent} -> Row;
        {ok,Bytes} ->
            #{<<"graphAtomOrder">> := null,<<"total">> := 3297,<<"passed">> := Passed,
              <<"exceptions">> := 631,<<"traces">> := 631,<<"failures">> := Failures} = json:decode(Bytes),
            true = Passed + length(Failures) =:= 3297,
            true = lists:all(fun(#{<<"Module">> := M}) -> M =:= <<"graph">> end,Failures),
            Row#{ambient => #{exact => Passed,total => 3297,failures => length(Failures),
                              reportSha256 => hash(Bytes)}}
    end.

compiler_module(#{<<"Functions">> := Public, <<"Closure">> := Graph, <<"Input">> := Input} = Row,Captures,Cases) ->
    #{module := Name} = Report = linked_module(Row,Captures,Cases,library),
    All = Public ++ maps:get(<<"PrivateFunctions">>,Graph),
    Dynamic = lists:sort(lists:append([Edges || #{<<"DynamicCalls">> := Edges} <- All])),
    Dynamic = case Name of
        <<"graph">> -> [<<"CFun/2">>,<<"EFun/2">>,<<"F/2">>,<<"F/2">>,<<"Fun/3">>,
                        <<"NFun/2">>,<<"SF/3">>,<<"SF/3">>,<<"VFun/2">>];
        <<"asn1ct_name">> -> [];
        <<"rec_env">> -> [<<"F/1">>,<<"F/1">>,<<"F/1">>,<<"F/2">>];
        <<"versions">> -> [];
        <<"beam_call_types">> -> [<<"ListFun/1">>];
        <<"beam_dict">> -> [];
        <<"beam_ssa">> -> [<<"F/2">>,<<"F/2">>,<<"Fun/1">>,<<"Fun/2">>,<<"Fun/2">>,<<"Fun/2">>,
                           <<"Fun/3">>,<<"Fun/3">>,<<"P/1">>,<<"P/1">>,<<"Split/3">>,<<"erlang:Bif/1">>,
                           <<"erlang:Bif/2">>,<<"erlang:Bif/3">>];
        <<"beam_ssa_ss">> -> [];
        <<"beam_types">> -> [<<"Order/2">>,<<"Rearrange/1">>,<<"ToOtp29/1">>];
        <<"prettypr">> -> [<<"F/2">>]
    end,
    Callbacks = maps:get(<<"Callbacks">>,Input,[]),
    true = lists:all(fun(#{values := N}) -> N > 0 end,maps:get(entries,Report)),
    Report#{callbackEntries => Callbacks, releaseCallbacks => length(Callbacks), dynamicCalls => Dynamic,
            inlineDeclarations => maps:get(<<"InlineDeclarations">>,Graph,[]),
            directDependencies => maps:get(<<"RequiredModules">>,Graph)}.
