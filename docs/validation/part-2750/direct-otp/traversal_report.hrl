%% Every public or private registry call must resolve to the selected
%% dependency. A fallback supplied by the caller remains a dynamic edge.
traversal_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"TraversalModuleCount">> := 4,
      <<"TraversalFunctionCount">> := 10, <<"TraversalHelperCount">> := 14,
      <<"TraversalModules">> := Descriptions} = json:decode(Manifest),
    Bytes = file(Run,"traversal.etf"),
    Captures = binary_to_term(Bytes),
    {Beam,Selected,Consumer,[]} = binary_to_term(file(Run,"traversal-consumer.etf")),
    Selected = lists:sort([M || {M,_,_,_,_,_,_} <- Captures]),
    4 = length(Selected),
    Direct = lists:sort(lists:append([rows(M,Rows) || {M,_,_,_,_,Rows,_} <- Captures])),
    Connected = lists:sort([{M,F,length(Args),element(1,Result)} || {M,F,Args,Result} <- Consumer]),
    1472 = length(Direct),
    15 = length(Connected),
    10 = length(groups(Direct)),
    true = groups(Direct) =:= groups(Connected),
    25 = Negative = binary_to_integer(string:trim(file(Run,"traversal-rejections.txt"))),
    Details = [traversal_description(Description,Captures,Direct,Connected) || Description <- Descriptions],
    14 = lists:sum([N || #{privateBodies := N} <- Details]),
    Modes = [traversal_mode(Run,Mode,Direct,Captures)
             || Mode <- ["Managed","Beam","Isolated","OriginalLists"]],
    Mixed = traversal_mode(Run,"Connected",Connected,Captures),
    #{moduleCount => length(Details), mfaCount => length(groups(Direct)), privateBodies => 14,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),
      consumerImageSha256 => hash(Beam), modes => Modes ++ [Mixed], modules => Details}.

traversal_mode(Run,Mode,Cases,Captures) ->
    File = "Traversal-" ++ Mode ++ ".json",
    #{<<"owners">> := Owners, <<"consumers">> := [], <<"individuallySelected">> := Individuals} =
        json:decode(file(Run,File)),
    Strict = Mode =:= "Managed" orelse Mode =:= "Isolated",
    Individuals = case Strict of true -> 4; false -> 0 end,
    [Lists] = [Row || #{<<"Module">> := <<"lists">>} = Row <- Owners],
    case Mode of
        "OriginalLists" ->
            #{<<"backend">> := <<"Beam">>, <<"InputSha256">> := Digest} = Lists,
            Digest = hash(read("src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.beam"));
        _ ->
            #{<<"backend">> := <<"Managed">>, <<"assemblies">> := [_|_]} = Lists
    end,
    Targets = [erlang || #{<<"Module">> := <<"erlang">>, <<"backend">> := <<"Managed">>} <- Owners],
    Targets = case Strict of true -> []; false -> [erlang] end,
    true = length(Owners) =:= length(Captures) + length(Targets) + 1,
    Rows = [erlang:delete_element(7,Row) || Row <- Captures],
    Result = verify(Run,Mode,Cases,Rows,"Traversal-"),
    Result#{listsSelection => Lists}.

traversal_description(#{<<"Input">> := #{<<"Module">> := Name, <<"ImageSha256">> := Digest,
                                           <<"Sha256">> := Source, <<"StackFile">> := File},
                        <<"Generated">> := Output, <<"GeneratedSha256">> := Compiled,
                        <<"Functions">> := Public, <<"Closure">> := Graph},Captures,Direct,Connected) ->
    M = binary_to_atom(Name),
    {M,_,Stored,Exports,Imports,_,Deps} = lists:keyfind(M,1,Captures),
    Digest = list_to_binary(Stored),
    Compiled = hash(read(Output)),
    Expected = lists:sort([fa(F,A) || {F,A} <- Exports]),
    Expected = lists:sort([Entry || #{<<"Mfa">> := Entry} <- Public]),
    #{<<"RequiredModules">> := Required, <<"PrivateFunctions">> := Private} = Graph,
    Required = [atom_to_binary(D) || D <- Deps],
    All = Public ++ Private,
    Calls = lists:usort(lists:append([maps:get(<<"RegistryCalls">>,Fun) || Fun <- All])),
    Calls = lists:sort([iolist_to_binary([atom_to_binary(Module),":",fa(F,A)])
                        || {Module,F,A} <- Imports, Module =/= erlang]),
    Dynamic = [#{caller => Caller, targets => Edges}
               || #{<<"Mfa">> := Caller, <<"DynamicCalls">> := Edges} <- All],
    Dynamic = case M of
        beam_utils -> [#{caller => <<"label/3">>, targets => [<<"Fb/1">>]}];
        _ -> []
    end,
    Details = [begin
        {N,E} = counts(M,F,A,Direct),
        {C,T} = counts(M,F,A,Connected),
        #{mfa => fa(F,A), calls => N, values => N-E, exceptionStacks => E,
          connected => C, connectedExceptions => T}
    end || {F,A} <- Exports],
    #{module => Name, sourceSha256 => Source, beamSha256 => Digest,
      generatedSha256 => Compiled, stackFile => File, privateBodies => length(Private),
      registryCalls => Calls, dynamicCalls => Dynamic, entries => Details}.
