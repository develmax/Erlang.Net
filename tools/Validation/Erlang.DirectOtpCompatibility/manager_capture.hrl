%% Stateful calls run in order in one process. The replay mirrors that
%% boundary and keeps each module's process dictionary and ETS owner local.
manager_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    erlang:process_flag(trap_exit,true),
    ok = logger:set_primary_config(level,emergency),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"ManagerModules">> := Modules} = json:decode(Plan),
    14 = length(Modules),
    Captures = [manager_module(Root,Row) || Row <- Modules],
    47 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Path = filename:join(Output,"manager.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[{minor_version,2}])),
    Counts = lists:foldl(fun({Kind,_,_,_,_},Acc) ->
                              maps:update_with(Kind,fun(N) -> N+1 end,1,Acc)
                         end,#{},Cases),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    io:format("~p manager modules, ~p calls, ~p exceptions, ~p~n",
              [length(Modules),length(Cases),Errors,Counts]).

manager_module(Root,#{<<"Input">> := Input, <<"Closure">> := Graph,
                       <<"Functions">> := Functions}) ->
    {M,Image,Sha,Exports,Imports,_} = pin(Root,Input),
    {M,Bytes,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,[{attribute,_,file,{File,_}}|_]}}]}} =
        beam_lib:chunks(Bytes,[abstract_code]),
    true = list_to_binary(File) =:= maps:get(<<"StackFile">>,Input),
    Deps = [binary_to_atom(D) || D <- maps:get(<<"RequiredModules">>,Graph)],
    Bodies = Functions ++ maps:get(<<"PrivateFunctions">>,Graph),
    Resolved = lists:usort(lists:append([maps:get(<<"RegistryCalls">>,Fun) || Fun <- Bodies])),
    {Added,Removed} = case M of
        asn1ct_table -> {[{erlang,'not',1}],[{erlang,error,1},{erlang,'=/=',2}]};
        megaco_stats -> {[],[{erlang,error,1},{erlang,raise,3}]};
        random -> {[{erlang,'/',2},{erlang,'-',2}],[]};
        wxDataObject -> {[],[{erlang,error,1}]};
        diameter_misc_sup ->
            {ok,{M,Id}} = beam_lib:md5(Bytes),
            true = binary:encode_hex(Id) =:= maps:get(<<"CallbackFingerprint">>,Input),
            {ok,{M,[{"FunT",<<1:32,Index:32,1:32,_Label:32,0:32,0:32,_Old:32>>},{atoms,Atoms}]}} =
                beam_lib:chunks(Bytes,["FunT",atoms]),
            {Index,spec} = lists:keyfind(Index,1,Atoms),
            {[],[]};
        _ -> {[],[]}
    end,
    true = Removed -- Imports =:= [],
    Expected = [mfa(M0,F,A) || {M0,F,A} <- (Imports -- Removed) ++ Added,
                               M0 =/= erlang orelse F =/= get_module_info],
    Resolved = lists:sort(Expected),
    Cases = manager_cases(M,Exports),
    Exports = lists:usort([{F,length(Args)} || {_,_,F,Args,_} <- Cases]),
    case M of
        wxDataObject ->
            %% This base class has only an unconditional error clause.
            true = lists:all(fun({_,_,_,_,{exception,error,{badtype,M0},_}}) -> M0 =:= M end,Cases);
        _ -> Exports = lists:usort([{F,length(Args)} || {_,_,F,Args,{value,_}} <- Cases])
    end,
    {{M,Image,Sha,Exports,Imports,[]},Deps,Cases}.

manager_cases(asn1ct_table,_) -> table_sequence();
manager_cases(megaco_stats,_) -> counter_sequence();
manager_cases(random,_) -> random_sequence();
manager_cases(M,Exports) -> lists:append([manager_cases(M,F,A) || {F,A} <- Exports]).

manager_cases(diameter_misc_sup = M,start_link = F,0) ->
    [duplicate_start(M,F,[],M),startup_error(M,F,[],diameter,[],diameter_sync)];
manager_cases(mnesia_checkpoint_sup = M,start = F,0) ->
    [duplicate_start(M,F,[],M),lifecycle(M,F,[],M)];
manager_cases(ssl_dist_admin_sup = M,start_link = F,0) ->
    [duplicate_start(M,F,[],M),startup_error(M,F,[],ssl,[ssl_admin_sup],ssl_pem_cache)];
manager_cases(ssl_dist_admin_sup = M,init = F,1) ->
    [ssl_environment(M,F,[[]],Values) || Values <- ssl_configurations()] ++
        service_terms(M,F,[[X] || X <- samples(),X =/= []]);
manager_cases(tftp_app = M,start = F,2) ->
    Args = [normal,[]],
    [lifecycle(M,F,Args,tftp_sup),duplicate_start(M,F,Args,tftp_sup),tftp_application(M,F,Args)];
manager_cases(M,behaviour_info = F,1) ->
    service_terms(M,F,[[X] || X <- [callbacks,optional_callbacks,unknown|samples()]]);
manager_cases(M,F,A) ->
    service_terms(M,F,[lists:duplicate(A,X) || X <- samples()]).

tftp_application(M,F,Args) ->
    undefined = application:get_env(tftp,services),
    Services = [{tftpd,[{port,32}]}],
    ok = application:set_env(tftp,services,Services),
    try
        {rollback,{M,[M,tftp_sup]},F,Args,Value} = startup_error(M,F,Args,tftp,[tftp_sup],tftp),
        {services,{M,Services},F,Args,Value}
    after
        ok = application:unset_env(tftp,services)
    end.

manager_sequence(M,Actions) ->
    [{direct,none,F,Args,call(M,F,Args)} || {F,Args} <- Actions].

%% Compare state across reseeding, implicit draws and explicit-state draws.
%% Integer boundaries include both negative shifts and non-small operands.
random_sequence() ->
    erase(random_seed),
    M = random,
    Seeds = [-1 bsl 490,-1 bsl 65,-3,-1,0,1,27,65537,1 bsl 80,(1 bsl 135) + 37,
             {0,0,0},{-3,12,97},{30268,30306,30322},{1 bsl 75,-1 bsl 71,2}],
    Sizes = [1,2,7,42,1 bsl 52,1 bsl 91],
    Series = [{seed0,[]},{uniform,[]},{seed,[]},{uniform,[]},{seed,[]},{seed,[3,2,4]}] ++
        lists:append([[{seed,[S]},{uniform,[]}|
                       [{uniform,[N]} || N <- Sizes]] || S <- Seeds]) ++
        [{uniform,[]} || _ <- lists:seq(1,257)] ++ [{seed,[]}],
    States = [{0,0,0},{1,2,3},{3172,9814,20125},{-1,-2,-3},{17,-5,1 bsl 80},
              {1 bsl 129,1 bsl 66,-1 bsl 333},{30269,30307,30323}],
    Draws = [{uniform_s,[S]} || S <- States] ++
            [{uniform_s,[N,S]} || S <- States,N <- Sizes],
    Bad = [{seed,[X]} || X <- samples()] ++
          [{seed,Values} || X <- samples(), Values <- [[X,2,3],[1,X,3],[1,2,X]]] ++
          [{uniform,[X]} || X <- samples()] ++
          [{uniform_s,[X]} || X <- samples()] ++
          [{uniform_s,[X,{1,2,3}]} || X <- samples()] ++
          [{uniform_s,[1,X]} || X <- samples()] ++
          [{uniform_s,[S]} || X <- samples(), S <- [{X,2,3},{1,X,3},{1,2,X}]],
    Scenarios = [dictionary_case(M,random_seed,S,F,Args)
                 || S <- [malformed,{1,2},{a,b,c},{-3,1 bsl 99,5}],
                    {F,Args} <- [{uniform,[]},{uniform,[4]},{seed,[]}]],
    Large = 1 bsl 2100,
    Extremes = [{uniform_s,[Large,{1,2,3}]},{uniform_s,[Large,{0,0,0}]},
                {seed,[Large]},{seed,[-Large]},{seed,[Large,-Large,3]},
                {uniform,[Large]},{seed,[]}],
    manager_sequence(M,Series ++ Draws ++ Bad ++ Extremes) ++ Scenarios.

dictionary_case(M,Key,Value,F,Args) ->
    Before = put(Key,Value),
    try
        {dictionary,{M,{Key,Value}},F,Args,call(M,F,Args)}
    after
        case Before of undefined -> erase(Key); _ -> put(Key,Before) end
    end.

table_sequence() ->
    M = asn1ct_table,
    A = direct_otp_asn1_alpha,
    B = direct_otp_asn1_beta,
    C = direct_otp_asn1_missing,
    undefined = get(A),
    undefined = get(B),
    undefined = get(C),
    Data = [{X,{item,X}} || X <- samples()],
    Steps = [{exists,[A]},{delete,[A]},{new,[A]},{exists,[A]},{size,[A]},{to_list,[A]},
             {new_reuse,[A]},{new_reuse,[B]},{exists,[B]},{size,[B]},{insert,[A,{item,1}]},
             {lookup,[A,item]},{insert,[A,{item,2}]},{match,[A,{item,'$1'}]},
             {to_list,[A]},{lookup,[A,missing]},{lookup,[B,item]}] ++
            [{insert,[A,Pair]} || Pair <- Data] ++
            [{lookup,[A,Key]} || {Key,_} <- Data] ++
            [{insert,[B,[{2,two},{3,three}]]},{lookup,[B,3]},{size,[A]},{size,[B]},
             {delete,[[A,[B,C],A]]},{exists,[A]},{exists,[B]},
             {new,[A]},{delete,[[[A]|bad]]},{exists,[A]},
             {new,[B]},{delete,[[B,1.5,C]]},{exists,[B]},
             {size,[C]},{lookup,[C,item]},{match,[C,{item,'$1'}]},{to_list,[C]},
             {insert,[C,{key,value}]},{delete,[[]]}] ++
            [{delete,[X]} || X <- [42,1.0,<<>>,{},#{},[1|foo],[[1]]]] ++
            [{new,[X]} || X <- [42,1.0,<<>>,{},#{},[1|foo],[[1]]]],
    Nest = fun(Leaf) -> lists:foldl(fun(_,Inside) -> [Inside] end, Leaf, lists:seq(1,18)) end,
    More = [{new,[A]},{delete,[Nest(A)]},{exists,[A]},
            {new,[B]},{delete,[Nest([B|bad])]},{exists,[B]},{delete,[Nest(3)]}],
    Rows = manager_sequence(M,Steps ++ More),
    undefined = get(A),
    undefined = get(B),
    Rows ++ [dictionary_case(M,C,bad_table,F,[C]) || F <- [new,new_reuse,exists,delete]].

counter_sequence() ->
    M = megaco_stats,
    A = direct_otp_counters,
    B = direct_otp_empty_counters,
    C = direct_otp_missing_counters,
    Handles = [{peer,5},{peer,2},<<"peer">>,42,42.0],
    Init = [{init,[B]},{get_stats,[B]},{reset_stats,[B]},{init,[A,[seen,lost]]},
            {get_stats,[A]},{get_stats,[A,seen]},{get_stats,[A,missing]},
            {reset_stats,[A,missing]},{inc,[A,seen]},{inc,[A,lost,3]},
            {get_stats,[A]},{inc,[A,lost,1 bsl 72]},{get_stats,[A,lost]},
            {inc,[A,unlisted]},{get_stats,[A,unlisted]},{reset_stats,[A,unlisted]}],
    Steps = lists:append([[{inc,[A,H,received]},{inc,[A,H,received,3]},{inc,[A,H,sent,case is_float(H) of true -> 19; false -> 18 end]},
                           {get_stats,[A,H]},{get_stats,[A,H,missing]},
                           {get_stats,[A,H,received]},{get_stats,[A,H,sent]}] || H <- Handles]),
    Reset = [{get_stats,[A]},{reset_stats,[A,seen]},{get_stats,[A]}] ++
            [{reset_stats,[A,H]} || H <- Handles] ++
            [{reset_stats,[A]},{get_stats,[A]},{get_stats,[A,{peer,0}]},
             {get_stats,[A,{peer,0},missing]},{reset_stats,[A,{peer,0}]},
             {inc,[A,seen,7]},{inc,[A,1,received,5]},{reset_stats,[A]},{get_stats,[A]}],
    Fail = [{inc,[A,X]} || X <- samples()] ++
           [{inc,[A,seen,X]} || X <- samples()] ++
           [{inc,[A,handle,sent,X]} || X <- samples()] ++
           [{get_stats,[A,handle,X]} || X <- samples()] ++
           [{init,[A]},{get_stats,[C]},{reset_stats,[C]},{inc,[C,seen]},
            {get_stats,[C,seen]},{reset_stats,[C,seen]},{get_stats,[C,1,seen]}],
    try
        Rows = [manager_counter(M,F,Args,A,[1|Handles]) || {F,Args} <- Init ++ Steps ++ Reset ++ Fail],
        true = ets:delete(A,seen),
        Rows ++ [{missing_counter,M,F,[A],call(M,F,[A])} || F <- [get_stats,reset_stats]]
    after
        true = ets:delete(A),
        true = ets:delete(B)
    end.

%% A set matches by VM-specific bucket order. Check the unmodified row
%% sequence against this VM's table snapshot before comparing by counter.
%% Verify the outer handle sequence too. Numerically equal integer and
%% float handles retain their native order and remain separate keys.
manager_counter(M,F,[A] = Args,A,Handles) when F =:= get_stats; F =:= reset_stats ->
    Keys = [Key || [Key] <- ets:match(A,{{'$1','_'},'_'})],
    Ordered = lists:sort(lists:uniq(lists:reverse(Keys))),
    Before = maps:from_list([{K,manager_rows(A,K)} || K <- Handles]),
    {value,{ok,Result}} = call(M,F,Args),
    {Globals,Native} = lists:splitwith(fun({K,_}) -> is_atom(K) end,Result),
    Ordered = [K || {K,_} <- Native],
    Pairs = [begin
                 Value = maps:get(Key,Before),
                 {Key,lists:sort(Value)}
             end || {Key,Value} <- Native],
    %% Tie-break only numerically equal integer and float handles.
    Compare = Globals ++ lists:sort(fun({X,_},{Y,_}) ->
        X < Y orelse X =:= Y orelse (X == Y andalso is_integer(X))
    end,Pairs),
    {counters,{M,Handles},F,Args,{value,{ok,Compare}}};
manager_counter(M,F,[A,Handle] = Args,A,_) when not is_atom(Handle),
                                                (F =:= get_stats orelse F =:= reset_stats) ->
    Before = manager_rows(A,Handle),
    {value,{ok,Before}} = call(M,F,Args),
    {counters,{M,[Handle]},F,Args,{value,{ok,lists:sort(Before)}}};
manager_counter(M,F,Args,_,_) ->
    Result = case call(M,F,Args) of
        {exception,error,{case_clause,{'EXIT',{badarg,Trace}}},Outer} ->
            %% An inner catch returns the harness frames as data. Require
            %% the complete guest prefix and remove the escript suffix only.
            {Guest,Suffix} = lists:splitwith(fun({Owner,_,_,_}) -> Owner =/= ?MODULE end,Trace),
            [{ets,lookup,Args,_},{M,F,2,_}] = Guest,
            [{?MODULE,call,3,_}|_] = Suffix,
            true = lists:all(fun({Owner,_,_,_}) -> Owner =:= ?MODULE end,Suffix),
            {exception,error,{case_clause,{'EXIT',{badarg,Guest}}},Outer};
        Value -> Value
    end,
    {direct,none,F,Args,Result}.

manager_rows(A,Handle) ->
    [{Key,Count} || [Key,Count] <- ets:match(A,{{Handle,'$1'},'$2'})].
