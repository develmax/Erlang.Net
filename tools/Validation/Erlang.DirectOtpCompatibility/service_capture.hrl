%% Whole exported service APIs. Keep the exact caller image, registration
%% dependencies, supplied input and observed result separate.
service_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    erlang:process_flag(trap_exit,true),
    ok = logger:set_primary_config(level,emergency),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"ServiceModules">> := Modules} = json:decode(Plan),
    13 = length(Modules),
    Captures = [service_module(Root,Row) || Row <- Modules],
    81 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Path = filename:join(Output,"service.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[{minor_version,2}])),
    Counts = lists:foldl(fun({Kind,_,_,_,_},Acc) ->
                              maps:update_with(Kind,fun(N) -> N+1 end,1,Acc)
                         end,#{},Cases),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    io:format("~p service modules, ~p calls, ~p exceptions, ~p~n",
              [length(Modules),length(Cases),Errors,Counts]).

service_module(Root,#{<<"Input">> := Input, <<"Closure">> := Graph,
                      <<"Functions">> := Functions}) ->
    {M,Image,Sha,Exports,Imports,_} = pin(Root,Input),
    {M,Bytes,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,[{attribute,_,file,{File,_}}|_]}}]}} =
        beam_lib:chunks(Bytes,[abstract_code]),
    true = list_to_binary(File) =:= maps:get(<<"StackFile">>,Input),
    Deps = [binary_to_atom(D) || D <- maps:get(<<"RequiredModules">>,Graph)],
    Bodies = Functions ++ maps:get(<<"PrivateFunctions">>,Graph),
    Resolved = lists:usort(lists:append([maps:get(<<"RegistryCalls">>,Fun) || Fun <- Bodies])),
    Extra = case M of megaco_timer -> [{erlang,setelement,3}]; _ -> [] end,
    Resolved = lists:sort([mfa(M0,F,A) || {M0,F,A} <- Imports ++ Extra,
                           M0 =/= erlang orelse (F =/= get_module_info andalso F =/= error andalso F =/= '>=')]),
    Cases = case M of
        logger_config -> logger_configuration();
        _ -> lists:append([service_cases(M,F,A) || {F,A} <- Exports])
    end,
    Exports = lists:usort([{F,length(Args)} || {_,_,F,Args,{value,_}} <- Cases]),
    {{M,Image,Sha,Exports,Imports,[]},Deps,Cases}.

service_cases(et,F,A) ->
    service_terms(et,F,[[X|lists:seq(1,A-1)] || X <- samples()]);
service_cases(ssl_server_session_cache_db,F,A) ->
    service_terms(ssl_server_session_cache_db,F,cache_terms(F,A));
service_cases(megaco_timer,F,1) ->
    Terms = [{megaco_incr_timer,W,K,I,Max}
             || W <- [-1,0,3,1 bsl 128,bad,1.5], K <- [0,2,-1,0.5,bad], I <- [-9,0,4,bad],
                Max <- [0,1,2,-1,infinity,infinity_restartable,bad]],
    Nested = case F of
                 restart -> [{T,timeout} || T <- Terms];
                 _ -> []
             end,
    More = [infinity,infinity_restartable,{megaco_incr_timer,1},{megaco_incr_timer,1,1,1,1,1}],
    service_terms(megaco_timer,F,[[X] || X <- samples() ++ More ++ Terms ++ Nested]);
service_cases(alarm_handler,F,A) ->
    alarm_cases(F,A);
service_cases(M,F,A) when F =:= init; F =:= stop ->
    linked_cases(M,F,A);
service_cases(M,start,0) when M =:= diameter_etcp_sup; M =:= diameter_sctp_sup; M =:= diameter_tcp_sup ->
    [transport_children(M)];
service_cases(M,start_child,1) ->
    transport_cases(M);
service_cases(M,start_link,1) ->
    Args = [M],
    [lifecycle(M,start_link,Args,M), duplicate_start(M,start_link,Args,M)] ++
        case M of
            diameter_etcp_sup -> service_terms(M,start_link,[[bad]]);
            _ -> []
        end;
service_cases(M,F,0) when F =:= start_link; F =:= start ->
    [lifecycle(M,F,[],M), duplicate_start(M,F,[],M)];
service_cases(megaco_misc_sup,start,2) ->
    [duplicate_start(megaco_misc_sup,start,[normal,[]],megaco_misc_sup)] ++
        service_terms(megaco_misc_sup,start,[[bad,[]],[normal,[]],[normal,[a]]]);
service_cases(megaco_misc_sup,start_permanent_worker,4) ->
    [request(megaco_misc_sup,start_permanent_worker,megaco_misc_sup,[worker,start,[data],Extra])
     || Extra <- [[],[module],[a|b],bad]];
service_cases(megaco_trans_sup,start_trans_sender,5) ->
    service_restarts(megaco_trans_sup,start_trans_sender,[{channel,1},100,2048,6,7]);
service_cases(mnesia_ext_sup,stop_proc,1) ->
    [exchange(mnesia_ext_sup,stop_proc,[worker],[ok])];
service_cases(mnesia_ext_sup,start_proc,A) ->
    Base = [worker,gen_event,start_link,[]],
    Arguments = case A of
        4 -> [Base];
        5 -> [Base ++ [Opts] || Opts <- [[],[restart],[{type,supervisor}],
            [{restart,permanent},{shutdown,3000},{type,worker},{modules,[first,second]}],
            [{restart,temporary},{restart,permanent},{shutdown,brutal_kill}]]]
    end,
    Invalid = case A of
        4 -> [];
        5 ->
            BadOptions = [bad,undefined,#{},0,[a|bad],[restart|bad],
                          [restart,shutdown|bad],[restart,shutdown,type|bad]],
            service_terms(mnesia_ext_sup,start_proc,[Base ++ [Opts] || Opts <- BadOptions])
    end,
    Invalid ++ lists:append([service_restarts(mnesia_ext_sup,start_proc,Args) || Args <- Arguments]);
service_cases(M,F,A) when M =:= snmpa_misc_sup; M =:= snmpm_misc_sup ->
    snmp_commands(M,F,A).

service_terms(M,F,Inputs) ->
    [{direct,none,F,Args,call(M,F,Args)} || Args <- Inputs].

cache_terms(init,1) -> [[X] || X <- samples()];
cache_terms(terminate,1) -> [[X] || X <- samples()];
cache_terms(F,A) ->
    Data = [{1,one},{3,three},{a,atom},{{key,1},tuple},{[a],list}],
    Caches = [gb_trees:from_orddict(lists:sublist(Data,N)) || N <- lists:seq(0,length(Data))],
    Keys = [0,1,1.0,3,a,{key,1},[a],<<2:3>>],
    case {F,A} of
        {size,1} -> [[T] || T <- Caches];
        {update,3} -> [[T,K,{ticket,V}] || T <- Caches,K <- Keys,V <- [foo,#{id => 1}]];
        {_,2} -> [[T,K] || T <- Caches,K <- Keys]
    end.

alarm_cases(start_link,0) ->
    [alarm_case(start_link,[]),duplicate_start(alarm_handler,start_link,[],alarm_handler)];
alarm_cases(set_alarm,1) ->
    [alarm_case(set_alarm,[{test,X}]) || X <- samples()];
alarm_cases(clear_alarm,1) ->
    [alarm_case(clear_alarm,[Id]) || Id <- [first,second,missing]];
alarm_cases(get_alarms,0) ->
    [alarm_case(get_alarms,[])];
alarm_cases(add_alarm_handler,A) ->
    Tail = case A of 1 -> []; 2 -> [[]] end,
    [alarm_case(add_alarm_handler,[ct_master_status|Tail])] ++
        service_terms(alarm_handler,add_alarm_handler,[[X|Tail] || X <- [1,[],{},<<>>]]);
alarm_cases(delete_alarm_handler,1) ->
    [alarm_case(delete_alarm_handler,[Name]) || Name <- [unknown,ct_master_status]] ++
        service_terms(alarm_handler,delete_alarm_handler,[[1],[[]]]);
alarm_cases(handle_event,2) ->
    States = [[],[{first,1},{second,2},{first,3}],[a|b],bad],
    Events = [{set_alarm,{first,4}},{clear_alarm,first},{clear_alarm,missing},unknown],
    service_terms(alarm_handler,handle_event,[[E,S] || E <- Events,S <- States]);
alarm_cases(F,A) ->
    service_terms(alarm_handler,F,[lists:duplicate(A,X) || X <- [get_alarms,swap|samples()]]).

alarm_case(F,Args) ->
    {ok,Pid} = alarm_handler:start_link(),
    Pid = whereis(alarm_handler),
    try
        Value = case F of
            start_link -> ok;
            _ ->
                ok = alarm_handler:set_alarm({first,1}),
                ok = alarm_handler:set_alarm({second,2}),
                case F of
                    delete_alarm_handler -> ok = alarm_handler:add_alarm_handler(ct_master_status);
                    _ -> ok
                end,
                apply(alarm_handler,F,Args)
        end,
        State = alarm_handler:get_alarms(),
        Handlers = gen_event:which_handlers(Pid),
        {alarms,alarm_handler,F,Args,{value,{Value,State,Handlers}}}
    after
        ok = gen_event:stop(Pid)
    end.

transport_children(M) ->
    {ok,Sup} = diameter_transport_sup:start_link(),
    try
        {ok,Last} = M:start(),
        Children = supervisor:which_children(Sup),
        [{_,Last,supervisor,[M]}|_] = Children,
        Identities = [begin
            Pid = whereis(Name),
            true = is_process_alive(Pid),
            [] = supervisor:which_children(Pid),
            {Name,Type,Modules}
        end || {Name,Pid,Type,Modules} <- Children],
        {transport,diameter_transport_sup,start,[],{value,{ok,Identities}}}
    after
        ok = supervisor:stop(Sup)
    end.

transport_cases(diameter_etcp_sup = M) ->
    [request(M,start_child,M,[X]) || X <- samples()];
transport_cases(M) ->
    Pairs = case M of
        diameter_tcp_sup -> [{accept,diameter_tcp_transport_sup},{connect,diameter_tcp_transport_sup},
            {listen,diameter_tcp_listener_sup},{monitor,diameter_tcp_monitor_sup}];
        diameter_sctp_sup -> [{accept,diameter_sctp_transport_sup},{connect,diameter_sctp_transport_sup},
            {listen,diameter_sctp_listener_sup},{monitor,diameter_sctp_transport_sup}]
    end,
    [request(M,start_child,Name,[{Kind,Data}]) || {Kind,Name} <- Pairs, Data <- [[],{a,b},<<1:4>>]] ++
        service_terms(M,start_child,[[X] || X <- [{},{unknown,42},{1},bad,[],1]]).

service_restarts(M,F,Args) ->
    [exchange(M,F,Args,Rs) || Rs <- [[{ok,started}],[{error,failed}],[{error,already_present},{ok,restarted}]]].

snmp_commands(M,F,A) when F =:= stop_mib_server; F =:= stop_net_if; F =:= stop_note_store ->
    Args = lists:duplicate(A,ref),
    [exchange(M,F,Args,[ok,ok]),exchange(M,F,Args,[{error,not_found},{error,missing}])
     |service_terms(M,F,[Args])];
snmp_commands(M,F,_) ->
    {Key,Args} = case {M,F} of
        {snmpa_misc_sup,start_mib_server} -> {{mib,ref},[high,ref,[mibs],[options]]};
        {snmpa_misc_sup,start_net_if} -> {{net_if,ref},[normal,store,ref,master,custom,[]]};
        {snmpa_misc_sup,start_note_store} -> {{note_store,ref},[low,ref,[options]]};
        {snmpm_misc_sup,start_net_if} -> {net_if,[custom,store]};
        {snmpm_misc_sup,start_note_store} -> {note_store,[normal,[]]}
    end,
    Installed = [{Key,child,worker,[custom]}],
    Reuse = case F of
        start_mib_server -> [Installed];
        _ -> [Installed,ok,ok,{ok,replaced}]
    end,
    [exchange(M,F,Args,Rs) || Rs <- [[[],{ok,started}],[[],{error,failed}],Reuse]].

%% The observer receives requests through a real supervisor API call. It
%% replies in sequence and never uses expected requests to decide a response.
exchange(M,F,Args,Replies) ->
    Self = self(),
    Pid = spawn(fun() -> exchange_loop(Self,Replies,[]) end),
    true = register(M,Pid),
    try
        Value = apply(M,F,Args),
        Pid ! finish,
        receive
            {Pid,[],Observed} ->
                Messages = [exchange_identity(M,F,Self,Msg) || Msg <- Observed],
                {exchange,{M,Replies},F,Args,{value,{Value,Messages}}}
        after 5000 -> error({missing_messages,M,F})
        end
    after
        case whereis(M) of Pid -> true = unregister(M); _ -> ok end,
        Pid ! stop
    end.

exchange_loop(Caller,Replies,Requests) ->
    receive
        {'$gen_call',From,Request} ->
            case Replies of
                [Next|Rest] ->
                    gen_server:reply(From,Next),
                    exchange_loop(Caller,Rest,[Request|Requests]);
                [] ->
                    gen_server:reply(From,unexpected),
                    exchange_loop(Caller,[unexpected],[Request|Requests])
            end;
        finish -> Caller ! {self(),Replies,lists:reverse(Requests)};
        stop -> ok
    end.

exchange_identity(snmpm_misc_sup,start_net_if,Self,
                  {start_child,{Id,{Module,start_link,[Self,Store]},R,S,T,Ms}}) ->
    {start_child,{Id,{Module,start_link,[caller_pid,Store]},R,S,T,Ms}};
exchange_identity(_,_,_,Request) -> Request.

%% Exercise the same ordered state transitions on an independent table.
%% The escript is a private oracle VM. Restore the logging keys and remove
%% the table before continuing with the other service cases.
logger_configuration() ->
    Table = direct_otp_logger_table,
    Old = [{K,V} || {{logger_config,_} = K,V} <- persistent_term:get()],
    try
        Tid = logger_config:new(Table),
        Tid = ets:whereis(Table),
        Table = ets:info(Tid,name),
        Started = {config,Table,new,[Table],{value,Table}},
        Test = fun({F,A}) ->
            Args = case A of [table_ref|Rest] -> [Tid|Rest]; _ -> A end,
            {config,Table,F,A,call(logger_config,F,Args)}
        end,
        [Started] ++ [ordered_failure(P) || P <- [first,second,third]] ++
            [Test(Action) || Action <- configuration_steps()]
    after
        true = ets:delete(Table),
        Changed = [{K,V} || {{logger_config,_} = K,V} <- persistent_term:get()],
        lists:foreach(fun({K,_}) -> persistent_term:erase(K) end,Changed -- Old),
        lists:foreach(fun({K,V}) -> persistent_term:put(K,V) end,Old -- Changed)
    end.

%% Each VM can enumerate the table differently. Choose the poison key by
%% its position in the observed snapshot, verify that position after the
%% write, then compare the complete guest stack without rewriting frames.
ordered_failure(Position) ->
    Modules = [direct_otp_one,direct_otp_two,direct_otp_three],
    ok = logger_config:set_module_level(Modules,notice),
    try
        Keys = fun() ->
            [Key || {{logger_config,M} = Key,_} <- persistent_term:get(),
                    lists:member(M,Modules)]
        end,
        [A,B,C] = Before = Keys(),
        Target = case Position of first -> A; second -> B; third -> C end,
        ok = persistent_term:put(Target,undefined),
        Before = Keys(),
        {exception,error,badarith,Trace} = E = call(logger_config,get_module_level,[]),
        Expected = case Position of first -> 3; _ -> 4 end,
        Expected = length(Trace),
        {ordered,Position,get_module_level,[],E}
    after
        ok = logger_config:unset_module_level(Modules)
    end.

configuration_steps() ->
    Levels = [none,emergency,alert,critical,error,warning,notice,info,debug,all],
    Modules = [direct_otp_alpha,direct_otp_beta],
    Read = [{get,[table_ref,primary]},{get,[table_ref]},{get_module_level,[]}],
    Bad = [bad,undefined,[],{},0,1.0],
    %% Deleting proxy leaves an undefined atom in the module cache.
    %% Exercise that arithmetic failure before inserting other overrides.
    %% persistent_term:get/0 enumeration order differs between VMs and an
    %% earlier accepted override adds a suspended list constructor.
    Prefix = [{level_to_int,[L]} || L <- Levels ++ Bad] ++
        [{exist,[table_ref,primary]},{get,[table_ref,absent]},{get,[table_ref,absent,notice]},
         {create,[table_ref,proxy,#{mode => test}]},{get,[table_ref,proxy]},
         {set,[table_ref,proxy,#{mode => changed}]},{get,[table_ref,proxy]},
         {get,[table_ref,proxy,error]},{delete,[table_ref,proxy]},{get_module_level,[]},
         {delete,[table_ref,absent]},{get_module_level,[]},
         {create,[table_ref,first,#{level => warning}]},{get,[table_ref]},{get_module_level,[]},
         {exist,[table_ref,first]},{get,[table_ref,first,error]},{get,[table_ref,first,info]},
         {set,[table_ref,first,#{level => debug}]},{get,[table_ref,first,debug]},
         {delete,[table_ref,first]},{get,[table_ref,first,error]},
         {get_module_level,[]},{unset_module_level,[all]}] ++
        [{F,[table_ref,first,C]} || F <- [create,set],C <- [#{},bad,#{level => bogus}]],
    Bounds = lists:append([begin
        [{set,[table_ref,primary,#{level => Level}]},
         {exist,[table_ref,primary]}] ++ Read ++
        [{allow,[L]} || L <- Levels ++ Bad] ++
        [{allow,[L,M]} || M <- Modules,L <- Levels ++ Bad] ++
        [{set_module_level,[Modules,Level]},{get_module_level,[]},
         {set,[table_ref,primary,#{level => emergency}]},{get_module_level,[]}] ++
        [{allow,[L,M]} || M <- Modules,L <- Levels] ++
        [{unset_module_level,[[direct_otp_alpha]]},{get_module_level,[]},
         {unset_module_level,[all]},{get_module_level,[]}]
    end || Level <- Levels]),
    Suffix = [{set_module_level,[Modules,bogus]},
              {set_module_level,[[direct_otp_alpha,direct_otp_beta|bad],info]},
              {get_module_level,[]},{set_module_level,[bad,debug]},
              {unset_module_level,[[direct_otp_alpha|bad]]},{get_module_level,[]},
              {unset_module_level,[bad]},{unset_module_level,[all]},
              {delete,[table_ref,primary]},{get,[table_ref,primary]}],
    Prefix ++ Bounds ++ Suffix.
