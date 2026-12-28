%% Whole exported server APIs. Keep the exact caller image, registration
%% dependencies, supplied input and observed result separate.
server_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    erlang:process_flag(trap_exit,true),
    ok = logger:set_primary_config(level,emergency),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"ServerModules">> := Modules} = json:decode(Plan),
    12 = length(Modules),
    Captures = [server_module(Root,Row) || Row <- Modules],
    57 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Path = filename:join(Output,"server.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[{minor_version,2}])),
    Counts = lists:foldl(fun({Kind,_,_,_,_},Acc) ->
                              maps:update_with(Kind,fun(N) -> N+1 end,1,Acc)
                         end,#{},Cases),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    io:format("~p server modules, ~p calls, ~p exceptions, ~p~n",
              [length(Modules),length(Cases),Errors,Counts]).

server_module(Root,#{<<"Input">> := Input, <<"Closure">> := Graph,
                      <<"Functions">> := Functions}) ->
    {M,Image,Sha,Exports,Imports,_} = pin(Root,Input),
    {M,Bytes,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,[{attribute,_,file,{File,_}}|_]}}]}} =
        beam_lib:chunks(Bytes,[abstract_code]),
    true = list_to_binary(File) =:= maps:get(<<"StackFile">>,Input),
    Deps = [binary_to_atom(D) || D <- maps:get(<<"RequiredModules">>,Graph)],
    Bodies = Functions ++ maps:get(<<"PrivateFunctions">>,Graph),
    Resolved = lists:usort(lists:append([maps:get(<<"RegistryCalls">>,Fun) || Fun <- Bodies])),

    %% These source calls become opcodes, or lower to a compiler error
    %% path. Keep the raw imports and source registry calls independent.
    {Added,Removed} = case M of
        dtls_connection_sup -> {[{erlang,send,2},{maps,get,3}],[{erlang,error,1}]};
        tls_dyn_connection_sup -> {[{erlang,send,2},{maps,get,3},{erlang,tl,1}],[{erlang,error,1}]};
        logger_filters -> {[],[{erlang,error,2}]};
        logger_handler_watcher -> {[{erlang,setelement,3}],[]};
        tftp_sup -> {[],[{erlang,error,1}]};
        _ -> {[],[]}
    end,
    true = Removed -- Imports =:= [],
    Expected = [mfa(M0,F,A) || {M0,F,A} <- (Imports -- Removed) ++ Added,
                               M0 =/= erlang orelse F =/= get_module_info],
    Resolved = lists:sort(Expected),
    Cases = lists:append([server_cases(M,F,A) || {F,A} <- Exports]),
    Exports = lists:usort([{F,length(Args)} || {_,_,F,Args,{value,_}} <- Cases]),
    {{M,Image,Sha,Exports,Imports,[]},Deps,Cases}.

server_cases(dbg_idb = M,F,_) ->
    Table = direct_otp_debugger,
    [debugger_table(M,F,Table,Db,Key)
     || Db <- [Table,{node(),Table}],Key <- [key,absent,1,1.0,<<3:3>>,{tuple,key},[key|tail]]];
server_cases(logger_filters,F,2) ->
    logger_filter_cases(F);
server_cases(logger_handler_watcher,F,A) ->
    watcher_cases(F,A);
server_cases(ssl_client_session_cache_db,F,A) ->
    client_cache_cases(F,A);
server_cases(tftp_logger = M,behaviour_info = F,1) ->
    service_terms(M,F,specific(M,F,1,undefined) ++ [[X] || X <- samples()]);
server_cases(tftp_logger = M,F,2) ->
    service_terms(M,F,[[Format,Data] || Format <- [info,<<"msg">>,"~p",[],[a|tail],0],
                                         Data <- [[],[arg],bad]]);
server_cases(tftp_sup,F,A) ->
    tftp_cases(F,A);
server_cases(ssl_admin_sup = M,F,A) when F =:= manager_opts; F =:= init ->
    Args = lists:duplicate(A,[]),
    [ssl_environment(M,F,Args,Values) || Values <- ssl_configurations()] ++
        case A of 0 -> []; 1 -> service_terms(M,F,[[X] || X <- samples(),X =/= []]) end;
server_cases(ssl_admin_sup = M,start_link,0) ->
    [duplicate_start(M,start_link,[],M),startup_error(M,start_link,[],ssl,[],ssl_pem_cache)];
server_cases(megaco_tcp_sup,F,A) ->
    megaco_tcp_cases(F,A);
server_cases(megaco_sup = M,start,2) ->
    [megaco_error(start,[normal,[]])] ++
        [duplicate_start(M,start,[normal,Arg],M) || Arg <- [[],extra]] ++
        service_terms(M,start,[[Bad,[]] || Bad <- samples()]);
server_cases(megaco_sup = M,start_sup_child = F,1) ->
    [request(M,F,M,[X]) || X <- [megaco_misc_sup,megaco_trans_sup|samples()]];
server_cases(megaco_sup = M,stop_sup_child = F,1) ->
    [exchange(M,F,[X],[ok,ok]) || X <- [megaco_misc_sup,megaco_trans_sup|samples()]];
server_cases(megaco_sup = M,start,0) ->
    [duplicate_start(M,start,[],M),megaco_error(start,[])];
server_cases(mnesia_kernel_sup = M,start,0) ->
    [duplicate_start(M,start,[],M),startup_error(M,start,[],mnesia,[],mnesia_monitor)];
server_cases(dtls_connection_sup = M,F,0) ->
    Name = dtls_name(F),
    [lifecycle(M,F,[],Name),duplicate_start(M,F,[],Name)];
server_cases(dtls_connection_sup = M,F,1) when F =:= start_child; F =:= start_child_dist ->
    [dtls_start(M,F,dtls_name(F),Opts,Mode) || Opts <- [#{},#{receiver_spawn_opts => [link]},
        #{receiver_spawn_opts => bad}],Mode <- [accept,refuse]] ++ service_terms(M,F,receiver_errors([]));
server_cases(tls_dyn_connection_sup = M,start_link = F,2) ->
    service_terms(M,F,[[bad,receiver_args(#{})]|receiver_errors([[]])]);
server_cases(tls_dyn_connection_sup = M,init = F,1) ->
    service_terms(M,F,[[[parent,Sender,Opts]] || Sender <- [[],[arg],bad],Opts <- [[],[link],bad]]) ++
        linked_cases(M,F,1);
server_cases(M,supervisor_timeout = F,1) ->
    service_terms(M,F,[[X] || X <- [infinity,brutal_kill|samples()]]);
server_cases(M,F,A) ->
    linked_cases(M,F,A).

debugger_table(M,F,Table,Db,Key) ->
    Table = ets:new(Table,[named_table,public,set]),
    try
        true = ets:insert(Table,{key,value}),
        Args = case F of
            insert -> [Db,Key,{stored,Key}];
            match_object -> [Db,{Key,'_'}];
            lookup -> [Db,Key]
        end,
        Value = apply(M,F,Args),
        {debugger,Table,F,Args,{value,{Value,lists:sort(ets:tab2list(Table))}}}
    after
        true = ets:delete(Table)
    end.

logger_filter_cases(domain = F) ->
    Domains = [[],[otp],[otp,sasl],[otp|tail],bad],
    Events = [#{meta => #{domain => D}} || D <- Domains] ++
             [#{meta => #{}},#{meta => bad},missing],
    service_terms(logger_filters,F,[[E,{Action,Op,Domain}]
        || E <- Events,Action <- [log,stop,bad],Op <- [super,sub,equal,not_equal,undefined,bad],Domain <- Domains]);
logger_filter_cases(level = F) ->
    Levels = [none,emergency,alert,critical,error,warning,notice,info,debug,all,bad],
    Events = [#{level => Level} || Level <- Levels] ++ [missing],
    service_terms(logger_filters,F,[[E,{Action,Op,L}] || E <- Events,Action <- [log,stop,bad],
        Op <- [eq,lt,gt,lteq,gteq,neq,bad], L <- Levels]);
logger_filter_cases(F) ->
    %% External pid with a different node, without starting distribution.
    Peer = binary_to_term(<<131,88,119,12,"direct@other",7:32,0:32,2:32>>),
    'direct@other' = node(Peer),
    Events = [#{msg => {report,#{label => {application,progress}}}},
              #{msg => {report,#{label => {application,error}}}},
              #{meta => #{gl => bad}},#{meta => #{gl => Peer}}|samples()],
    service_terms(logger_filters,F,[[E,Action] || E <- Events,Action <- [log,stop,bad]]).

watcher_cases(start_link = F,0) ->
    Name = logger_handler_watcher,
    Pid = whereis(Name),
    true = is_pid(Pid),
    {error,{already_started,Pid}} = Name:start_link(),
    [{watcher,Name,F,[],{value,{error,{already_started,target_pid}}}}];
watcher_cases(register_handler = F,2) ->
    Name = logger_handler_watcher,
    Id = direct_otp_handler,
    ok = Name:register_handler(Id,self()),
    {state,Handlers} = sys:get_state(Name),
    [{Id,Ref}] = [Pair || {K,_} = Pair <- Handlers,K =:= Id],
    true = is_reference(Ref),
    [{watcher,Name,F,[Id,caller_pid],{value,ok}}];
watcher_cases(handle_call = F,3) ->
    Name = logger_handler_watcher,
    Id = direct_otp_other_handler,
    [begin
        Args = [{register,Id,caller_pid},from,{state,Handlers}],
        {reply,ok,{state,Rows}} = Name:handle_call({register,Id,self()},from,{state,Handlers}),
        {Id,Ref} = lists:keyfind(Id,1,Rows),
        true = is_reference(Ref),
        true = erlang:demonitor(Ref),
        Result = {reply,ok,{state,lists:keyreplace(Id,1,Rows,{Id,monitor_ref})}},
        {watcher,Name,F,Args,{value,Result}}
     end || Handlers <- [[],[{Id,old},{other,kept}],[{other,kept}]]] ++
        service_terms(Name,F,[[bad,from,{state,[]}],[{register,Id,bad},from,{}]]);
watcher_cases(handle_info = F,2) ->
    States = [{state,[]},{state,[{direct_otp_handler,token},{second,other}]},{state,bad},{}],
    Infos = [{'DOWN',Ref,process,dead,Reason} || Ref <- [token,missing],Reason <- [shutdown,normal,error]],
    service_terms(logger_handler_watcher,F,[[Info,State] || Info <- [ignored|Infos],State <- States]);
watcher_cases(F,A) ->
    service_terms(logger_handler_watcher,F,[lists:duplicate(A,X) || X <- samples()]).

client_cache_cases(init = F,1) ->
    [client_cache(F,[Opts]) || Opts <- [[],[{role,client}],[role],[{role,first},{role,second}]]] ++
        service_terms(ssl_client_session_cache_db,F,[[X] || X <- [bad,[entry|bad],[{role,1}]]]);
client_cache_cases(foldl = F,3) ->
    [client_cache(F,[Fun,acc,table_ref]) || Fun <- [append_element,bad]] ++
        service_terms(ssl_client_session_cache_db,F,[[bad,fallback,missing]]);
client_cache_cases(terminate = F,1) -> [client_cache(F,[table_ref])];
client_cache_cases(size = F,1) -> [client_cache(F,[table_ref])];
client_cache_cases(select_session = F,2) ->
    [client_cache(F,[table_ref,K]) || K <- [local,peer,missing,'_',{a,b}]] ++
        service_terms(ssl_client_session_cache_db,F,[[missing,peer]]);
client_cache_cases(F,A) ->
    [client_cache(F,[table_ref,K|lists:duplicate(A-2,{new,K})])
     || K <- [{local,1},{peer,2},{peer,9},{missing,1},bad]] ++
        case F of
            lookup -> [client_cache(F,[table_ref,{peer,2.0}])|service_terms(ssl_client_session_cache_db,F,[[missing,key]])];
            _ -> []
        end.

client_cache(F,Args) ->
    M = ssl_client_session_cache_db,
    Seeds = [{{local,1},a},{{peer,2},b},{{peer,3},c}],
    Options = case F of init -> hd(Args); _ -> [{role,client}] end,
    Table = M:init(Options),
    try
        Owner = ets:info(Table,owner),
        true = Owner =:= self(),
        Result = case F of
            init ->
                {value,{ets:info(Table,name),ets:info(Table,type),ets:info(Table,protection)}};
            _ ->
                lists:foreach(fun({K,V}) -> true = M:update(Table,K,V) end,Seeds),
                Actual = [case X of
                              table_ref -> Table;
                              append_element -> fun erlang:append_element/2;
                              _ -> X
                          end || X <- Args],
                call(M,F,Actual)
        end,
        After = case F of
            terminate -> undefined = ets:info(Table);
            _ -> ets:tab2list(Table)
        end,
        Observation = case Result of
            {value,Value} -> {value,{Value,After}};
            %% ordered_set uses numeric key equality, the source pattern
            %% uses exact equality. This failure is outside try's catch.
            {exception,error,{try_clause,[{{peer,2},b}]},_} when F =:= lookup -> Result
        end,
        {cache,{M,Seeds},F,Args,Observation}
    after
        case ets:info(Table) of undefined -> ok; _ -> true = ets:delete(Table) end
    end.

ssl_configurations() ->
    Keys = [session_cb,session_cb_init_args,session_lifetime,client_session_ticket_store_size,
            client_session_ticket_lifetime],
    [[]|[lists:zip(Keys,Values) || Values <-
        [[ssl_client_session_cache_db,[{role,client}],3600,100,200],
         [bad,not_list,0,0,0],[42,[a],-3,-4,-5],[{},[],1.0,1.0,bad],
         [ssl_server_session_cache_db,[arg|tail],1 bsl 72,1 bsl 65,1]]]].

ssl_environment(M,F,Args,Values) ->
    Before = [{K,application:get_env(ssl,K)} || {K,_} <- Values],
    try
        lists:foreach(fun({K,V}) -> ok = application:set_env(ssl,K,V) end,Values),
        {environment,{M,Values},F,Args,call(M,F,Args)}
    after
        lists:foreach(fun({K,undefined}) -> ok = application:unset_env(ssl,K);
                         ({K,{ok,V}}) -> ok = application:set_env(ssl,K,V)
                      end,Before)
    end.

dtls_name(F) when F =:= start_link_dist; F =:= start_child_dist -> dtls_connection_sup_dist;
dtls_name(_) -> dtls_connection_sup.

receiver_args(Opts) -> [client,host,port,socket,{Opts,one,two},user,callback].

receiver_errors(Prefix) -> [Prefix ++ [Args] || Args <- [receiver_args(bad),receiver_args([]),
    [one,two,three,four,{#{}},six,seven]|samples()]].

dtls_start(M,F,Name,Opts,Mode) ->
    Args = receiver_args(Opts),
    Caller = self(),
    Pid = spawn(fun() ->
        receive
            {'$gen_call',From,{start_child,[Caller,Spawn]}} ->
                case Mode of
                    accept ->
                        gen_server:reply(From,{ok,self()}),
                        receive {Caller,options,Args} -> Caller ! {self(),Spawn,Args} end;
                    refuse ->
                        gen_server:reply(From,{error,refused}),
                        Caller ! {self(),Spawn,none}
                end,
                receive stop -> ok end
        end
    end),
    true = register(Name,Pid),
    try
        Result = case {Mode,apply(M,F,[Args])} of
            {accept,{ok,Pid}} -> {ok,target_pid};
            {refuse,{error,refused} = Error} -> Error
        end,
        receive
            {Pid,Spawn,Options} ->
                {dtls,{M,{Name,Mode}},F,[Args],{value,{Result,Spawn,Options}}}
        after 5000 -> error({missing_options,F})
        end
    after
        true = unregister(Name),
        Pid ! stop
    end.

%% Match a host that deliberately excludes the final dynamic worker.
%% Load the preceding OTP children from the pinned release first. Only
%% this disposable oracle VM changes its code path.
startup_error(M,F,Args,App,Preceding,Missing) ->
    Path = filename:join(code:lib_dir(App),"ebin"),
    Names = [M|Preceding],
    lists:foreach(fun(Name) ->
        {module,Name} = code:ensure_loaded(Name),
        undefined = whereis(Name)
    end,Names),
    false = code:is_loaded(Missing),
    true = code:del_path(App),
    try
        {error,{shutdown,{failed_to_start_child,_,{'EXIT',{undef,[{Missing,_,_,[]}|_]}}}}} = R =
            apply(M,F,Args),
        lists:foreach(fun(Name) -> undefined = whereis(Name) end,Names),
        {rollback,{M,Names},F,Args,{value,R}}
    after
        true = code:add_patha(Path)
    end.

megaco_error(F,Args) ->
    startup_error(megaco_sup,F,Args,megaco,[megaco_misc_sup,megaco_trans_sup],megaco_config).

megaco_tcp_cases(start_link = F,0) ->
    [startup_error(megaco_tcp_sup,F,[],megaco,[megaco_tcp_accept_sup],megaco_tcp_connection_sup)];
megaco_tcp_cases(init = F,1) ->
    M = megaco_tcp_sup,
    Self = self(),
    {ok,{Flags,[A,B,{Id,{Mod,start_link,[{Self,[]}]},Restart,Time,Type,Modules}]}} = M:init([]),
    Child = {Id,{Mod,start_link,[{caller_pid,[]}]},Restart,Time,Type,Modules},
    [{tcp_init,M,F,[[]],{value,{ok,{Flags,[A,B,Child]}}}}] ++
        service_terms(M,F,[[X] || X <- samples(),X =/= []]);
megaco_tcp_cases(start_accept_child = F,2) ->
    M = megaco_tcp_sup,
    [exchange(M,F,[M,Data],[Reply]) || Data <- samples(),Reply <- [{ok,child},{error,failed}]];
megaco_tcp_cases(F,1) ->
    M = megaco_tcp_sup,
    Accept = {megaco_tcp_accept_sup,accept,supervisor,[]},
    Conn = {megaco_tcp_connection_sup,conn,supervisor,[]},
    [exchange(M,F,[M],[Rows]) || Rows <- [[],[Accept],[Conn],[Accept,Conn],[Conn,Accept]]];
megaco_tcp_cases(F,A) ->
    linked_cases(megaco_tcp_sup,F,A).

tftp_cases(start_link = F,1) ->
    M = tftp_sup,
    [lifecycle(M,F,[[]],M),duplicate_start(M,F,[[]],M),
     startup_error(M,F,[[{tftpd,[{port,32}]}]],tftp,[],tftp)];
tftp_cases(start_child = F,1) ->
    M = tftp_sup,
    [request(M,F,M,[Opts]) || Opts <- [[{port,23}],[extra,{port,1},{port,2}],[{port,1 bsl 68}]]];
tftp_cases(init = F,1) ->
    Child = {tftpd,[{port,123}]},
    Inputs = [[],[Child],[other,Child,Child],[other|bad],[Child|bad],[Child,Child|bad],[{tftpd,bad}]],
    service_terms(tftp_sup,F,[[[X]] || X <- Inputs] ++ [[X] || X <- samples()]) ++ [tftp_unique()];
tftp_cases(stop_child = F,1) ->
    [tftp_worker(F,Mode) || Mode <- [empty,installed]] ++
        service_terms(tftp_sup,F,[[X] || X <- samples()]);
tftp_cases(which_children = F,0) ->
    [tftp_worker(F,Mode) || Mode <- [empty,installed]].

tftp_unique() ->
    Options = [[],[{port,0}],[{port,-1}],[{port,1.0}],[{port,bad}]],
    Args = [[[{tftpd,O} || O <- Options]]],
    {ok,{Flags,Children}} = apply(tftp_sup,init,Args),
    Ids = [Id || {{tftpd,Id},_,_,_,_,_} <- Children, is_integer(Id),Id > 0],
    true = length(Options) =:= length(lists:usort(Ids)),
    Normal = [setelement(1,C,{tftpd,positive_id}) || C <- Children],
    {unique,tftp_sup,init,Args,{value,{ok,{Flags,Normal}}}}.

tftp_worker(F,Mode) ->
    M = tftp_sup,
    {ok,Sup} = M:start_link([]),
    try
        Pid = case Mode of
            empty -> self();
            installed ->
                Spec = {worker,{gen_event,start_link,[]},transient,1000,worker,[gen_event]},
                {ok,Worker} = supervisor:start_child(Sup,Spec),
                Worker
        end,
        Args = case F of stop_child -> [target_pid]; which_children -> [] end,
        Value = case {F,Mode} of
            {stop_child,_} -> M:stop_child(Pid);
            {which_children,empty} -> [] = M:which_children();
            {which_children,installed} ->
                [{tftpd,Pid}] = M:which_children(),
                [{tftpd,target_pid}]
        end,
        After = supervisor:count_children(Sup),
        {worker,Mode,F,Args,{value,{Value,After}}}
    after
        ok = supervisor:stop(Sup)
    end.
