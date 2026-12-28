#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

%% Development-only census of release syntax. No module is loaded from the
%% selected images. Decode the pinned Dbgi chunk as data without invoking a
%% compiler or a module-specific debug-information backend.
main([Inventory,Output]) ->
    <<"29.2.1">> = string:trim(read(filename:join(code:root_dir(),"releases/29/OTP_VERSION"))),
    "17.1.4" = erlang:system_info(version),
    Input = read(Inventory),
    #{<<"baseline">> := #{<<"tag">> := <<"OTP-29.2.1">>, <<"commit">> := Revision},
      <<"modules">> := Rows} = json:decode(Input),
    Manifest = read("tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"Commit">> := Revision, <<"Modules">> := [_|_]} = Profiles = json:decode(Manifest),
    Plans = [Modules || {Name,Modules} <- maps:to_list(Profiles),
                         lists:suffix("Modules",binary_to_list(Name))],
    Bodies = lists:append(Plans),
    Generated = maps:from_list([{N,Es} || #{<<"Input">> := #{<<"Module">> := N,
        <<"Exports">> := Es}} <- Bodies]),
    true = map_size(Generated) =:= length(Bodies),
    Strict = maps:from_list([{N,Es} || #{<<"name">> := N, <<"selectedManaged">> := Es,
        <<"strictStartup">> := <<"Selected">>} <- Rows, Es =/= []]),
    % These scenarios are explicit assumptions. They include complete original
    % export sets and never turn static feasibility into execution evidence.
    Collections = lists:map(fun erlang:atom_to_binary/1,
        [array,dict,digraph,digraph_utils,gb_sets,gb_trees,sets,sofs]),
    Core = lists:map(fun erlang:atom_to_binary/1,[cerl,cerl_trees,cerl_clauses]),
    Baseline = maps:merge(Strict,Generated),
    BeforeCollections = maps:without(Collections ++ Core,Baseline),
    WithSets = supplement(Rows,Baseline,Collections),
    WithCore = supplement(Rows,WithSets,Core),
    Analysed = [module(Row,Generated,BeforeCollections,Baseline,WithSets,WithCore) || Row <- Rows],
    true = length(Analysed) =:= length(lists:usort([M || #{module := M} <- Analysed])),
    Remaining = [Row || #{candidate := true} = Row <- Analysed],
    Candidates = [Row || #{module := M} = Row <- Remaining, not lists:member(M,Collections ++ Core)],
    Before = [Row || #{missingBeforeCollections := []} = Row <- Candidates],
    Available = [Row || #{missing := []} = Row <- Candidates],
    AfterCollections = [Row || #{missingCollections := []} = Row <- Candidates],
    AfterCore = [Row || #{missingCore := []} = Row <- Candidates],
    NewlyReachable = AfterCore -- Available,
    Groups = #{allImages => volume(Analysed), allCandidates => volume(Remaining),
        candidatesExcludingAssumptions => volume(Candidates),
        beforeCollections => volume(Before), gainedWithCollections => ranking(AfterCollections -- Before),
        strictWithGenerated => volume(Available), afterCollections => volume(AfterCollections),
        afterCore => volume(AfterCore), newlyReachable => ranking(NewlyReachable),
        reachableModules => ranking(AfterCore),
        inventoryStates => census(Analysed,fun(#{state := State}) -> [State] end),
        candidateFeatures => census(Candidates,fun(#{features := Features}) -> Features end),
        reachableFeatures => census(AfterCore,fun(#{features := Features}) -> Features end),
        importedModules => lists:sublist(census(Candidates,fun(#{missingCore := Missing}) ->
            lists:usort([owner(Call) || Call <- Missing]) end),50),
        singleMissingOwner => census(Candidates,fun(#{missingCore := Missing}) ->
            case lists:usort([owner(Call) || Call <- Missing]) of [Only] -> [Only]; _ -> [] end end),
        importedFunctions => lists:sublist(census(AfterCore,fun(#{external := Calls}) -> Calls end),60),
        syntaxClasses => census(AfterCore,fun(#{barriers := Barriers}) -> Barriers end),
        syntaxCombinations => census(AfterCore,fun(#{barriers := Classes}) ->
            [case Classes of [] -> <<"no_categorical_blocker">>; _ -> join(Classes) end] end),
        sourceForms => census(Analysed,fun(#{debugInfo := Info}) -> [Info] end)},
    Summary = #{otp => <<"29.2.1">>, revision => Revision,
        inventorySha256 => hash(Input), manifestSha256 => hash(Manifest),
        strictModules => lists:sort(maps:keys(Strict)), generatedModules => lists:sort(maps:keys(Generated)),
        additionalCollections => lists:sort(maps:keys(WithSets) -- maps:keys(Baseline)),
        additionalCore => lists:sort(maps:keys(WithCore) -- maps:keys(WithSets)), groups => Groups},
    ok = filelib:ensure_dir(filename:join(Output,"modules.json")),
    ok = file:write_file(filename:join(Output,"modules.json"),[json:encode(Analysed),"\n"]),
    save(Output,"summary.json",Summary),
    io:format("~p~n",[maps:with([allImages,allCandidates,beforeCollections,strictWithGenerated,afterCollections,afterCore],Groups)]).

read(File) ->
    {ok,Bytes} = file:read_file(File),
    Bytes.

save(Output,Name,Term) ->
    ok = file:write_file(filename:join(Output,Name),[string:trim(iolist_to_binary(json:format(Term))),"\n"]).

hash(Bin) -> binary:encode_hex(crypto:hash(sha256,Bin)).

supplement(Rows,Base,Names) ->
    Extra = [{M,Es} || #{<<"name">> := M, <<"original">> := #{<<"exports">> := Es}} <- Rows,
                      lists:member(M,Names)],
    true = length(Extra) =:= length(Names),
    maps:merge(Base,maps:from_list(Extra)).

owner(Call) -> hd(binary:split(Call,<<":">>)).

missing(Calls,Implementations) ->
    [Call || Call <- Calls, [M,Signature] <- [binary:split(Call,<<":">>)],
             not lists:member(Signature,maps:get(M,Implementations,[]))].

module(#{<<"name">> := Name, <<"application">> := Application, <<"implementation">> := State,
         <<"vendorBeam">> := <<"src/Otp/Original/",_/binary>> = Path,
         <<"vendorSource">> := Source, <<"callersAwaitingRegistrations">> := Callers,
         <<"apiCount">> := Api, <<"nativeSignals">> := Signals, <<"staticNatives">> := Native,
         <<"original">> := #{<<"sha256">> := Digest, <<"imports">> := Imports, <<"exports">> := Exports}},
       Generated,Before,Base,Sets,Core) ->
    false = lists:member(<<"..">>,binary:split(Path,<<"/">>,[global])),
    Beam = read(Path),
    Digest = hash(Beam),
    {ok,{Mod,[{"Dbgi",Debug},{imports,Actual},{exports,ApiTable}]}} =
        beam_lib:chunks(Beam,["Dbgi",imports,exports],[allow_missing_chunks]),
    Name = atom_to_binary(Mod),
    true = lists:sort(Imports) =:= lists:sort([mfa(M,F,A) || {M,F,A} <- Actual]),
    true = lists:sort(Exports) =:= lists:sort([fa(F,A) || {F,A} <- ApiTable]),
    Calls = lists:usort([mfa(M,F,A) || {M,F,A} <- Actual, M =/= Mod,
        not (M =:= erlang andalso F =:= get_module_info andalso (A =:= 1 orelse A =:= 2))]),
    {Info,Features,Count} = syntax(Debug),
    Kind = case {maps:is_key(Name,Generated),State,Source,Native,Signals,Info} of
        {true,_,_,_,_,_} -> generated;
        {_,_,null,_,_,_} -> source_missing;
        {_,_,_,[_|_],_,_} -> native;
        {_,_,_,_,[_|_],_} -> native;
        {_,<<"BEAM-only">>,_,_,_,_} when Api =:= 0 -> empty_api;
        {_,<<"BEAM-only">>,_,_,_,abstract_code} -> candidate;
        {_,<<"BEAM-only">>,_,_,_,_} -> no_forms;
        _ -> registered
    end,
    #{module => Name, application => Application, state => Kind, candidate => Kind =:= candidate,
      publicEntries => Api, awaitingCallers => Callers, sourceFunctions => Count,
      debugInfo => Info, features => Features, external => Calls, barriers => barriers(Features),
      missingBeforeCollections => missing(Calls,Before),
      missing => missing(Calls,Base), missingCollections => missing(Calls,Sets),
      missingCore => missing(Calls,Core)}.

fa(F,A) -> iolist_to_binary([atom_to_binary(F),"/",integer_to_binary(A)]).
mfa(M,F,A) -> iolist_to_binary([atom_to_binary(M),":",fa(F,A)]).

volume(Rows) -> #{modules => length(Rows), publicEntries => lists:sum([N || #{publicEntries := N} <- Rows])}.

ranking(Rows) ->
    [M || {_,_,M} <- lists:sort([{-C,-N,Name} || #{module := Name,publicEntries := N,awaitingCallers := C} <- Rows])].

census(Rows,Select) ->
    Grouped = lists:foldl(fun(Row,Acc) ->
        lists:foldl(fun(Key,Counts) ->
            maps:update_with(Key,fun(Items) -> [Row|Items] end,[Row],Counts)
        end,Acc,lists:usort(Select(Row)))
    end,#{},Rows),
    [Details || {_,_,_,Details} <- lists:sort([begin
        #{publicEntries := N, modules := C} = Size = volume(Items),
        {-N,-C,Key,Size#{name => Key}}
    end || {Key,Items} <- maps:to_list(Grouped)])].

%% Review these families against the first three profiles of the generator.
%% Partial forms, static registry policies and actual compiler admission must
%% still be checked even when no categorical syntax barrier is observed.
barriers(Features) ->
    Groups = [
        {arithmetic,[arithmetic_or_boolean,unary_operator,float]},
        {binary,[bin,bin_element]},
        {comprehensions,[bc,mc,b_generate,m_generate,generate_strict,zip]},
        {dynamic_calls,[dynamic_remote,computed_function]},
        {exceptions,['try','catch']},
        {expressions,['if',block,'maybe',maybe_match,'else']},
        {fun_references,[local_fun_reference,external_fun_reference,named_fun]},
        {list_operators,[list_append,list_subtract]},
        {map_updates,[map_update]},
        {non_tail_recursion,[non_tail_recursion]},
        {receive_expression,['receive']},
        {record_access,[record_get,record_update]},
        {short_circuit,[short_circuit]}],
    [Group || {Group,Tags} <- Groups,
              lists:any(fun(Tag) -> lists:member(Tag,Features) end,Tags)].

join(Tags) -> iolist_to_binary(lists:join(<<"+">>,[atom_to_binary(Tag) || Tag <- Tags])).

syntax(missing_chunk) -> {missing,[],0};
syntax(Debug) ->
    case binary_to_term(Debug) of
        {debug_info_v1,erl_abstract_code,{Forms,_}} when is_list(Forms) ->
            Functions = [Form || {function,_,_,_,_} = Form <- Forms],
            Keys = maps:from_keys([{F,A} || {function,_,F,A,_} <- Functions],true),
            Features = lists:foldl(fun({function,_,F,A,Clauses},Acc) ->
                walk(Clauses,{F,A},true,Keys,Acc)
            end,#{},Functions),
            Flags = [Flag || {attribute,_,Flag,_} <- Forms, lists:member(Flag,[on_load,nifs,record,behaviour,behavior,callback])],
            {abstract_code,lists:usort(maps:keys(Features) ++ Flags),length(Functions)};
        {debug_info_v1,erl_abstract_code,_} -> {stripped,[],0};
        _ -> {other_backend,[],0}
    end.

walk([],_,_,_,Acc) -> Acc;
walk([Node|Rest],Fun,Tail,Keys,Acc) ->
    walk(Rest,Fun,Tail,Keys,walk(Node,Fun,Tail,Keys,Acc));
walk({clause,_,Heads,Guards,Body},Fun,Tail,Keys,Acc0) ->
    Acc1 = walk(Heads,Fun,false,Keys,Acc0),
    Acc2 = case Guards of
        [] -> Acc1;
        _ -> walk(Guards,Fun,false,Keys,Acc1#{guards => true})
    end,
    sequence(Body,Fun,Tail,Keys,Acc2);
walk({'case',_,Subject,Branches},Fun,Tail,Keys,Acc) ->
    Next = walk(Subject,Fun,false,Keys,Acc#{'case' => true}),
    walk(Branches,Fun,Tail,Keys,Next);
walk({'if',_,Branches},Fun,Tail,Keys,Acc) ->
    walk(Branches,Fun,Tail,Keys,Acc#{'if' => true});
walk({block,_,Body},Fun,Tail,Keys,Acc) ->
    sequence(Body,Fun,Tail,Keys,Acc#{block => true});
walk({call,_,Target,Args},Fun,Tail,Keys,Acc) ->
    Arity = length(Args),
    Kind = case Target of
        {atom,_,F} when {F,Arity} =:= Fun, Tail -> tail_recursion;
        {atom,_,F} when {F,Arity} =:= Fun -> non_tail_recursion;
        {atom,_,F} when is_map_key({F,Arity},Keys) -> local_call;
        {atom,_,_} -> bif_or_import;
        {remote,_,{atom,_,_},{atom,_,_}} -> static_remote;
        {remote,_,_,_} -> dynamic_remote;
        {var,_,_} -> fun_variable;
        _ -> computed_function
    end,
    walk([Target|Args],Fun,false,Keys,Acc#{Kind => true});
walk({op,_,Name,Left,Right},Fun,Tail,Keys,Acc) ->
    Kind = case Name of
        'andalso' -> short_circuit;
        'orelse' -> short_circuit;
        '++' -> list_append;
        '--' -> list_subtract;
        _ ->
            case erl_internal:comp_op(Name,2) of
                true -> comparison;
                false -> arithmetic_or_boolean
            end
    end,
    Next = walk(Left,Fun,false,Keys,Acc#{Kind => true}),
    walk(Right,Fun,Tail andalso Kind =:= short_circuit,Keys,Next);
walk({op,_,_,Arg},Fun,_,Keys,Acc) ->
    walk(Arg,Fun,false,Keys,Acc#{unary_operator => true});
walk({'fun',_,{clauses,Clauses}},Fun,_,Keys,Acc) ->
    walk(Clauses,Fun,false,Keys,Acc#{anonymous_function => true});
walk({'fun',_,{function,_,_}},_,_,_,Acc) -> Acc#{local_fun_reference => true};
walk({'fun',_,{function,_,_,_} = Ref},Fun,_,Keys,Acc) ->
    walk(tl(tuple_to_list(Ref)),Fun,false,Keys,Acc#{external_fun_reference => true});
walk({record_field,_,Value,_,Field},Fun,_,Keys,Acc) ->
    walk([Value,Field],Fun,false,Keys,Acc#{record_get => true});
walk({record,_,Value,_,Fields},Fun,_,Keys,Acc) ->
    walk([Value|Fields],Fun,false,Keys,Acc#{record_update => true});
walk({map,_,Fields},Fun,_,Keys,Acc) ->
    walk(Fields,Fun,false,Keys,Acc#{map_literal_or_pattern => true});
walk({map,_,Value,Fields},Fun,_,Keys,Acc) ->
    walk([Value|Fields],Fun,false,Keys,Acc#{map_update => true});
walk(Node,Fun,_,Keys,Acc) when is_tuple(Node), tuple_size(Node) >= 2, is_atom(element(1,Node)) ->
    [Kind,_|Fields] = tuple_to_list(Node),
    case Kind of
        Tag when Tag =:= atom; Tag =:= char; Tag =:= var; Tag =:= integer; Tag =:= nil; Tag =:= string -> Acc;
        _ -> walk(Fields,Fun,false,Keys,Acc#{Kind => true})
    end;
walk(_,_,_,_,Acc) -> Acc.

sequence([Last],Fun,Tail,Keys,Acc) -> walk(Last,Fun,Tail,Keys,Acc);
sequence([First|Rest],Fun,Tail,Keys,Acc) ->
    sequence(Rest,Fun,Tail,Keys,walk(First,Fun,false,Keys,Acc));
sequence([],_,_,_,Acc) -> Acc.
