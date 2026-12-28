%% Cross-check linked observations with the exact graph emitted from OTP.
linked_summary(Run,Manifest) ->
    #{<<"LinkedModuleCount">> := 25, <<"LinkedFunctionCount">> := 69,
      <<"LinkedHelperCount">> := 25, <<"LinkedModules">> := Descriptions} = json:decode(Manifest),
    Bytes = file(Run,"linked.etf"),
    Captures = binary_to_term(Bytes),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {{M,_,_,_,_,[]},_,Tests} <- Captures,
                           {_,_,F,Args,Result} <- Tests]),
    69 = length(groups(Cases)),
    681 = length(Cases),
    Modes = [linked_mode(Run,Mode,Cases,Captures) || Mode <- ["Managed","Beam","Isolated"]],
    Details = [linked_module(Row,Captures,Cases) || Row <- Descriptions],
    17 = Negative = binary_to_integer(string:trim(file(Run,"linked-rejections.txt"))),
    #{<<"refused">> := [<<"dets_sup -> supervisor:start_link/3">>,
                         <<"diameter_config_sup -> supervisor:start_child/2">>,
                         <<"odbc_app -> odbc_sup:init/1">>,
                         <<"runtime_tools -> runtime_tools_sup:init/1">>],
      <<"managed">> := <<"odbc_app">>, <<"callback">> := <<"odbc_sup">>,
      <<"InputSha256">> := Digest, <<"lifecycle">> := true} =
        Admission = json:decode(file(Run,"linked-admission.json")),
    {_,{odbc_app,odbc_sup,Callback,_,_}} = binary_to_term(file(Run,"linked-admission.etf")),
    Digest = hash(Callback),
    Targets = linked_targets(Captures,binary_to_term(file(Run,"direct-otp.etf"))),
    #{moduleCount => length(Details), mfaCount => length(groups(Cases)), privateBodies => 25,
      childSpecifications => Targets,
      negativeGeneratorCases => Negative, directCaptureSha256 => hash(Bytes),
      admission => Admission, modes => Modes, modules => Details}.

linked_mode(Run,Mode,Cases,Captures) ->
    Spec = #{prefix => "Linked-", modules => 25, entries => 69, total => 681, errors => 378,
             refused => 27, kinds => #{<<"direct">> => 567, <<"duplicate">> => 27,
                <<"request">> => 70, <<"lifecycle">> => 17},
             helpers => [<<"erlang">>,<<"erts_internal">>,<<"gen">>,<<"gen_server">>,<<"lists">>,<<"maps">>,
                         <<"odbc_sup">>,<<"proc_lib">>,<<"runtime_tools_sup">>,<<"supervisor">>,<<"sys">>]},
    callback_mode(Run,Mode,Cases,Captures,Spec).

callback_mode(Run,Mode,Cases,Captures,#{prefix := Prefix, modules := Modules, entries := Count,
              total := Total, errors := Errors, refused := Rejects, kinds := Kinds, helpers := Helpers}) ->
    Strict = Mode =/= "Beam",
    {Kind,Individuals,Refused} = case Strict of
        true -> {<<"Managed">>,Modules,Rejects};
        false -> {<<"Beam">>,0,0}
    end,
    #{<<"total">> := Total, <<"passed">> := Total, <<"exceptions">> := Errors, <<"traces">> := Errors,
      <<"ManagedOnly">> := Strict, <<"individuallySelected">> := Individuals,
      <<"moduleCount">> := Modules, <<"refused">> := Refused, <<"kinds">> := Kinds,
      <<"entries">> := Entries, <<"owners">> := Owners, <<"failures">> := []} =
        Result = json:decode(file(Run,Prefix ++ Mode ++ ".json")),
    Count = length(Entries),
    true = length(Owners) =:= Modules + length(Helpers),
    Expected = groups(Cases),
    Expected = lists:sort([begin
        #{<<"module">> := Name, <<"function">> := Function, <<"arity">> := A, <<"total">> := N,
          <<"passed">> := N, <<"exceptions">> := E, <<"traces">> := E} = Item,
        M = binary_to_atom(Name),
        F = binary_to_atom(Function),
        {N,E} = counts(M,F,A,Cases),
        {M,F,A}
    end || Item <- Entries]),
    Libraries = [begin
        Name = atom_to_binary(M),
        [#{<<"backend">> := Kind, <<"InputSha256">> := Sha, <<"assemblies">> := As}] =
            [Row || #{<<"Module">> := Actual} = Row <- Owners, Actual =:= Name],
        case Strict of true -> true = As =/= []; false -> Sha = list_to_binary(Digest) end,
        As
    end || {{M,_,Digest,_,_,[]},_,_} <- Captures],
    Helpers = lists:sort([Name || #{<<"Module">> := Name, <<"backend">> := <<"Managed">>} <- Owners,
                                  not lists:any(fun({{M,_,_,_,_,[]},_,_}) ->
                                                        Name =:= atom_to_binary(M)
                                                end,Captures)]),
    (maps:without([<<"entries">>,<<"owners">>,<<"failures">>],Result))#{
        selectedAssemblies => lists:usort(lists:append(Libraries)), managedDependencies => Helpers}.

linked_module(Row,Captures,Cases) ->
    linked_module(Row,Captures,Cases,linked).

linked_module(#{<<"Input">> := #{<<"Module">> := Name, <<"ImageSha256">> := Digest,
                                  <<"Sha256">> := Source, <<"StackFile">> := File},
                <<"Generated">> := Output, <<"GeneratedSha256">> := Compiled,
                <<"Functions">> := Functions, <<"Closure">> := Graph},Captures,Cases,Profile) ->
    M = binary_to_atom(Name),
    [{{M,_,Stored,Exports,Imports,[]},Deps,Tests}] =
        [Row || {{Mod,_,_,_,_,[]},_,_} = Row <- Captures, Mod =:= M],
    Digest = list_to_binary(Stored),
    Compiled = hash(read(Output)),
    Expected = lists:sort([fa(F,A) || {F,A} <- Exports]),
    Expected = lists:sort([Entry || #{<<"Mfa">> := Entry} <- Functions]),
    #{<<"RequiredModules">> := Required, <<"PrivateFunctions">> := Private} = Graph,
    Bodies = Functions ++ Private,
    Calls = lists:usort(lists:append([maps:get(<<"RegistryCalls">>,Fun) || Fun <- Bodies])),
    Resolved = case Profile of
        linked -> [{Module,F,A} || {Module,F,A} <- Imports, Module =/= erlang orelse F =:= atom_to_list];
        service -> service_imports(M,Imports);
        server -> server_imports(M,Imports);
        manager -> manager_imports(M,Imports);
        library -> library_imports(M,Imports)
    end,
    Calls = lists:sort([iolist_to_binary([atom_to_binary(Module),":",fa(F,A)])
                        || {Module,F,A} <- Resolved]),
    Required = [atom_to_binary(D) || D <- Deps],
    Details = [begin
        {N,E} = counts(M,F,A,Cases),
        Kinds = lists:usort([Kind || {Kind,_,Fn,Args,_} <- Tests, Fn =:= F, length(Args) =:= A]),
        #{mfa => fa(F,A), calls => N, values => N-E, exceptionStacks => E, exercises => Kinds}
    end || {F,A} <- Exports],
    #{module => Name, sourceSha256 => Source, beamSha256 => Digest, stackFile => File,
      generatedSha256 => Compiled, privateBodies => length(Private), registryCalls => Calls,
      entries => Details}.

%% A supervisor callback can return work for a different module. Report
%% these separately from calls executed by the generated bodies themselves.
linked_targets(Captures,Standalone) ->
    Registered = [begin
        Pairs = [{F,Args,Result} || {_,_,F,Args,Result} <- Cases],
        {M,Pairs}
    end || {{M,_,_,_,_,[]},_,Cases} <- Captures],
    External = [{M,Rows} || {M,_,_,_,_,Rows} <- Standalone,
                            M =:= runtime_tools_sup orelse M =:= odbc_sup],
    Targets = [begin
        [{Flags,Specs}|_] = [{Flags0,Specs0} || {init,[Input],{value,{ok,{Flags0,Specs0}}}} <- Rows,
                                                 Input =:= [] orelse Input =:= [[]] orelse Input =:= [x]],
        Strategy = case Flags of
                       {S,_,_} -> S;
                       #{} -> maps:get(strategy,Flags,one_for_one)
                   end,
        #{callback => M, strategy => Strategy, targets => [linked_target(Strategy,T) || T <- Specs]}
    end || {M,Rows} <- Registered ++ External, lists:keymember(init,1,Rows)],
    25 = length(Targets),
    [{diameter_transport_sup,Dynamic}] =
        [{M,Requests} || {M,Rows} <- Registered,
                         Requests <- [[{Name,Arg,Spec} || {start_child,[Name,Arg],
                                                          {value,{observed,{start_child,Spec}}}} <- Rows]],
                         Requests =/= []],
    true = lists:all(fun({Name,Arg,{Id,{Mod,start_link,[A]},permanent,infinity,supervisor,[B]}}) ->
                         Name =:= Id andalso Name =:= A andalso Arg =:= Mod andalso Arg =:= B
                     end,Dynamic),
    #{callbacks => Targets,
      dynamic => [#{module => diameter_transport_sup, entry => <<"start_child/2">>,
                    moduleFromArgument => 2, function => start_link, fixedArguments => 1}]}.

linked_target(Strategy,#{start := Target}) -> linked_destination(Strategy,Target);
linked_target(Strategy,{_,Target,_,_,_,_}) -> linked_destination(Strategy,Target).

linked_destination(Strategy,{Module,Function,Args}) ->
    Activation = case Strategy of simple_one_for_one -> start_child_adds_arguments; _ -> automatic end,
    #{module => Module, function => Function, fixedArguments => length(Args), activation => Activation}.
