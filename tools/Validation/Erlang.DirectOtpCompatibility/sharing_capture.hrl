%% Exercise the public sharing-state API on persistent graph snapshots.
%% The transitive graph module is selected in the same backend.
sharing_capture(Root, Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"CompilerModules">> := All} = json:decode(Plan),
    [Sharing,Graph] = [Row || #{<<"Input">> := #{<<"Module">> := Name}} = Row <- All,
                              Name =:= <<"beam_ssa_ss">> orelse Name =:= <<"graph">>],
    {{beam_ssa_ss,_,_,Exports,_,[]},Dependencies,Tests} = State = library_process(Root,Sharing),
    [erlang,graph,lists,maps,ordsets,sets] = Dependencies,
    19 = length(Exports),
    {{graph,_,_,Api,_,[]} = Pin,Required,GraphCases} = library_process(Root,Graph,fun graph_inputs/1),
    [erlang,lists,maps,ordsets,queue,sets] = Required,
    Compact = [hd([Row || {_,graph,N,Args,{value,_}} = Row <- GraphCases,
                          N =:= Name, length(Args) =:= Arity]) || {Name,Arity} <- Api],
    63 = length(Compact),
    Payload = [State,{Pin,Required,Compact}],
    Path = filename:join(Output,"sharing.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Payload,[deterministic,{minor_version,2}])),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Tests]),
    io:format("~p sharing calls, ~p exceptions, ~p graph controls~n",
              [length(Tests),Errors,length(Compact)]).

%% The optimizer emits one clause-only alias for the public status
%% accessor. The first merge2 clause also consumes a lexical fun index.
sharing_projections(beam_ssa_ss,Locals) ->
    Expected = lists:sort([<<"-extract_status_for_element/4-lc$^0/1-0-/2">>,
                           <<"-extract_status_for_element/4-lc$^1/1-1-/1">>,
                           <<"-get_status_of_extracted_element/3-lc$^0/1-0-/2">>,
                           <<"-get_status_of_extracted_element/3-lc$^1/1-1-/1">>,
                           <<"-merge2/4-lc$^1/1-0-/2">>,
                           <<"-prune/3-lc$^0/1-0-/1">>,
                           <<"-prune/4-lc$^0/1-0-/2">>,
                           <<"-prune_by_add/2-lc$^0/1-0-/2">>,
                           <<"-prune_by_add/4-lc$^0/1-0-/2">>,
                           <<"-get_alias_edges/2-lc$^0/1-0-/1">>,
                           <<"-get_alias_edges/2-lc$^1/1-1-/1">>,
                           <<"-merge_elements/4-lc$^0/1-0-/2">>]),
    Expected = [Name || Name <- Locals, binary:match(Name,<<"-lc$">>) =/= nomatch],
    true = lists:member(<<"-inlined-get_status/2-/2">>,Locals),
    ok;
sharing_projections(_,_) -> ok.

sharing_cases(M) ->
    [A,B,C,D,E,F] = Vars = [{b_var,I} || I <- lists:seq(1,6)],
    Blank = M:new(),
    {Base,101} = M:new([A,B,C],[unique,aliased,no_info],101),
    {Free,101} = M:new([A,B,C,D],[unique,unique,unique,unique],101),
    Struct = {unique,#{0=>unique,1=>aliased,2=>{unique,#{0=>unique}}}},
    {Shapes,105} = M:new([A,B],[Struct,unique],101),
    Derived = M:derive_from(D,A,Free),
    Forced = M:derive_from(E,A,Derived),
    Nested = M:embed_in(D,[{0,A},{1,B}],Free),
    Mixed = M:embed_in(D,[{0,A},{1,B},{2,plain},{3,{b_literal,123}}],M:add_var(D,unique,Base)),
    Read = M:extract(E,D,0,Nested),
    Again = M:extract(F,D,0,Read),
    Different = M:extract(F,D,1,Read),
    Chain = M:embed_in(E,[{0,D}],M:add_var(E,unique,Nested)),
    Two = M:extract(F,E,0,Chain),
    0 = M:size(Blank),
    unique = M:get_status(E,Read),
    aliased = M:get_status(E,Again),
    aliased = M:get_status(F,Again),
    unique = M:get_status(F,Different),
    aliased = M:get_status(A,Forced),
    %% The first merge_elements/4 guard uses map_size. Non-map no_info
    %% must reach a later clause. A malformed status fails by clause.
    [unique] = M:merge_in_args([D],[no_info],Derived),
    [unique] = M:merge_in_args([A],[{unique,#{}}],Free),
    [Struct] = M:merge_in_args([A],[Struct],Free),
    function_clause = try M:merge_in_args([A],[{unique,broken}],Free)
                      catch error:function_clause -> function_clause end,
    States = [Blank,Base,Free,Shapes,Derived,Forced,Nested,Mixed,Read,Again,Different,Chain,Two],
    Status = [unique,aliased,no_info,Struct,{unique,#{}},{unique,#{0=>no_info}},
              {unique,#{hd=>unique,tl=>aliased}},{unique,#{1=>{unique,#{4=>no_info}}}}],
    Pairs = [{S,T} || S <- States, T <- [Blank,Free,Base,Nested,Derived,Forced,Read,Different]],
    Calls = [{new,[]},{new,[[],[],0]},{new,[[A,B,C],[unique,aliased,no_info],7]},
             {merge_in_args,[[],[],Blank]},{initialize_in_args,[[]]},
             {merge_in_args,[[D],[no_info],Derived]},{merge_in_args,[[A],[{unique,#{}}],Free]},
             {merge_in_args,[[A],[Struct],Free]},{merge_in_args,[[A],[{unique,broken}],Free]},
             {initialize_in_args,[[unique,aliased]]},{initialize_in_args,[malformed]}] ++
        [{new,[[V],[S],101]} || V <- [A,B], S <- Status] ++
        [{meet_in_args,[L]} || L <- [[S] || S <- Status] ++ [[S,T] || S <- Status, T <- Status] ++
                 [[no_info,S,T,unique] || S <- Status, T <- Status]] ++
        [{F0,[S]} || S <- States, F0 <- [size,variables]] ++
        [{get_status,[V,S]} || S <- States, V <- Vars] ++
        [{F0,[V,St,S]} || F0 <- [add_var,set_status], S <- States,
             V <- [A,C,E], St <- [unique,aliased,no_info]] ++
        [{F0,[S,T]} || F0 <- [merge,forward_status], {S,T} <- Pairs] ++
        [{derive_from,[F,V,S]} || S <- States, V <- [A,B,C,D,E]] ++
        [{embed_in,[F,L,Input]} || S <- States, Input <- [S,M:add_var(F,unique,S)], L <- [[],[{hd,A},{tl,B}],[{0,D}],[{1,C},{1,C}],
             [{0,A},{1,plain},{2,{b_literal,[]}}]]] ++
        [{extract,[F,V,Index,S]} || S <- States, V <- [B,C,D,E], Index <- [0,1,hd]] ++
        [{set_call_result,[D,T,S,205]} || S <- [Blank,Base,Free,Shapes], T <- Status] ++
        sharing_arguments(States,Status,Vars) ++ sharing_pruning(M,States,Vars) ++
        sharing_failures(Blank,Base,A,B),
    library_calls(M,lists:uniq(fun assembler_key/1,Calls)).

sharing_arguments(States,Status,[A,B,C,D,E,F]) ->
    Values = [plain,A,B,C,D,E,{b_literal,42},{b_literal,[]},{b_literal,[1,2,3,4,5,6]},
              {b_literal,[{a,1}|tail]},{b_literal,{}},{b_literal,{5,[6],{7,{8,{9}}}}}],
    [{merge_in_args,[[V],[T],S]} || V <- Values,T <- Status,
                                     S <- [hd(States),lists:nth(2,States),lists:nth(9,States)]] ++
    [{merge_in_args,[[A,B,C,D],[no_info,unique,aliased,no_info],S]} || S <- States] ++
    [{phi,[F,Args,S,401]} || S <- States, Args <- [[],[A],[A,B],[C,D],[D,E],[D,D],[plain,A],
                                                      [{b_literal,{1,2}},A],[{b_literal,[1,2]}]]].

sharing_pruning(M,States,[A,B,C,D,E,F]) ->
    Sets = [sets:from_list(L,[{version,V}]) || L <- [[],[A],[B,C],[D],[E,F]], V <- [1,2]],
    Prunes = [{prune,[Live,Dead,S]} || Live <- Sets, Dead <- [sets:from_list([A]),
                     sets:from_list([D,E,F],[{version,1}])], S <- States] ++
             [{prune_by_add,[Live,S]} || Live <- Sets, S <- States],
    %% Both algorithms cap predecessor traversal at depth thirty.
    [First|Rest] = [{b_var,I} || I <- lists:seq(1,33)],
    {Long,Last} = lists:foldl(fun(To,{G,From}) ->
                                     {M:derive_from(To,From,G),To}
                             end,{M:add_var(First,unique,M:new()),First},Rest),
    Prunes ++ [{prune_by_add,[sets:from_list([Last]),Long]},
               {prune,[sets:from_list([{b_var,100}]),sets:from_list([Last]),Long]}].

sharing_failures(Blank,Base,A,B) ->
    Broken = [bad,{},[],#{},<<>>,1],
    [{F,Args} || X <- Broken, {F,Args} <-
       [{get_status,[X,Base]},{get_status,[A,X]},{new,[[A],[X],0]},{new,[X,[],0]},
        {new,[[A],[{unique,X}],0]},{size,[X]},{variables,[X]},
        {meet_in_args,[X]},{meet_in_args,[[X,unique]]},{meet_in_args,[[{unique,X},{unique,#{}}]]},
        {merge,[X,Blank]},{merge,[Base,X]},{forward_status,[Base,X]},
        {embed_in,[A,[X],Base]},{set_status,[X,unique,Base]},{set_call_result,[A,X,Base,1]},
        {set_call_result,[A,{unique,X},Base,1]},{prune,[X,sets:new(),Base]},
        {prune_by_add,[X,Base]},{merge_in_args,[[X],[no_info],Base]},
        {phi,[B,[X],Base,1]}]] ++
    [{new,[[A],[],0]},{new,[[],[unique],0]},{new,[[A],[{unique,#{0=>bad}}],101]},
     {merge_in_args,[[A],[],Base]},{merge_in_args,[[],[unique],Base]},
     {set_call_result,[A,{unique,#{0=>bad}},Base,17]},
     {set_status,[B,unique,Base]},{derive_from,[A,B,bad]},{extract,[A,B,0,bad]},
     {embed_in,[A,[{0,B}|bad],Base]},{phi,[A,[B|bad],Base,0]}].
