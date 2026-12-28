%% Focused OTP operations used by the generated supervisor callers.
linked_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,32),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"LinkedModules">> := Modules} = json:decode(Plan),
    25 = length(Modules),
    Captures = [linked_module(Root,Row) || Row <- Modules],
    69 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Path = filename:join(Output,"linked.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[{minor_version,2}])),
    linked_admission(Root,Output,Captures),
    Counts = lists:foldl(fun({Kind,_,_,_,_},Acc) ->
                              maps:update_with(Kind,fun(N) -> N+1 end,1,Acc)
                         end,#{},Cases),
    io:format("~p linked modules, ~p calls, ~p~n",[length(Captures),length(Cases),Counts]).

linked_module(Root,#{<<"Input">> := Input, <<"Closure">> := Graph,
                     <<"Functions">> := Functions}) ->
    {M,Image,Sha,Exports,Imports,_} = pin(Root,Input),
    {M,Bytes,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,[{attribute,_,file,{File,_}}|_]}}]}} =
        beam_lib:chunks(Bytes,[abstract_code]),
    true = list_to_binary(File) =:= maps:get(<<"StackFile">>,Input),
    Deps = [binary_to_atom(D) || D <- maps:get(<<"RequiredModules">>,Graph)],
    Expected = lists:sort([mfa(M0,F,A) || {M0,F,A} <- Imports, M0 =/= erlang]),
    Expected = lists:usort(lists:append([maps:get(<<"RegistryCalls">>,Fun) || Fun <- Functions])),
    Cases = lists:append([linked_cases(M,F,A) || {F,A} <- Exports]),
    Exports = lists:usort([{F,length(Args)} || {_,_,F,Args,{value,_}} <- Cases]),
    {{M,Image,Sha,Exports,Imports,[]},Deps,Cases}.

linked_cases(M,F,A) when F =:= init; F =:= terminate; F =:= stop; F =:= sup_name ->
    Data = lists:usort([lists:duplicate(A,X) || X <- [normal,dist,[[]],lists:seq(1,4)|samples()]]),
    [{direct,none,F,Args,call(M,F,Args)} || Args <- Data];
linked_cases(M,F,A) when F =:= start; F =:= start_link; F =:= start_link_dist ->
    Name = linked_name(M,F),
    Args = case {F,A} of
               {_,0} -> [];
               {start_link,1} -> [[]];
               {start,2} -> [normal,[]]
           end,
    Existing = case Name of
        anonymous -> [];
        _ -> [duplicate_start(M,F,Args,Name)]
    end,
    case lists:member(M,[dets_sup,disk_log_sup,diameter_config_sup,diameter_peer_fsm_sup,
                         diameter_service_sup,diameter_transport_sup,diameter_watchdog_sup,
                         ftp_sup,httpc_handler_sup,megaco_tcp_accept_sup,odbc_app,
                         ssl_listen_tracker_sup,tls_connection_sup,tls_server_session_ticket_sup]) of
        true -> [lifecycle(M,F,Args,Name)|Existing];
        false -> Existing
    end;
linked_cases(M,F,A) when F =:= start_child; F =:= start_child_dist ->
    Name = linked_name(M,F),
    [request(M,F,Name,[case {I,Name} of
                           {1,anonymous} -> target_pid;
                           _ -> {arg,I,Item}
                       end || I <- lists:seq(1,A)])
     || Item <- [ok,[a|b],-0.0,#{1 => x,1.0 => y},<<2:3>>]].

linked_name(megaco_tcp_accept_sup,_) -> anonymous;
linked_name(odbc_app,_) -> odbc_sup;
linked_name(runtime_tools,_) -> runtime_tools_sup;
linked_name(M,F) when F =:= start_link_dist; F =:= start_child_dist ->
    case M of
        ssl_listen_tracker_sup -> ssl_listen_tracker_sup_dist;
        tls_server_session_ticket_sup -> tls_server_session_ticket_sup_dist;
        tls_connection_sup -> tls_dist_connection_sup
    end;
linked_name(M,_) -> M.

duplicate_start(M,F,Args,Name) ->
    Pid = spawn(fun() -> receive finish -> ok end end),
    true = register(Name,Pid),
    try
        {error,{already_started,Pid}} = apply(M,F,Args),
        {duplicate,Name,F,Args,{value,{error,{already_started,target_pid}}}}
    after
        true = unregister(Name),
        Pid ! finish
    end.

lifecycle(M,F,Args,Name) ->
    {ok,Pid} = apply(M,F,Args),
    try
        case Name of anonymous -> ok; _ -> Pid = whereis(Name) end,
        [] = Children = supervisor:which_children(Pid),
        Counts = supervisor:count_children(Pid),
        {lifecycle,Name,F,Args,{value,{ok,Children,Counts}}}
    after
        ok = supervisor:stop(Pid),
        false = is_process_alive(Pid)
    end.

request(M,F,Name,Args) ->
    Pid = spawn(fun() ->
        receive
            {'$gen_call',From,Request} -> gen_server:reply(From,{observed,Request})
        end,
        receive finish -> ok end
    end),
    Actual = case Name of
                 anonymous -> [Pid|tl(Args)];
                 _ -> true = register(Name,Pid), Args
             end,
    try
        {observed,{start_child,_}} = Reply = apply(M,F,Actual),
        {request,Name,F,Args,{value,Reply}}
    after
        case Name of anonymous -> ok; _ -> true = unregister(Name) end,
        Pid ! finish
    end.

%% These intentionally incomplete images exercise startup diagnostics only.
%% The successful case calls the unmodified OTP callback module.
linked_admission(Root,Output,Captures) ->
    Rejections = [{dets_sup,supervisor,start_link,3,missing_image(supervisor,start_link,2)},
                  {diameter_config_sup,supervisor,start_child,2,missing_image(supervisor,start_link,3)},
                  {odbc_app,odbc_sup,init,1,missing_image(odbc_sup,init,0)},
                  {runtime_tools,runtime_tools_sup,init,1,missing_image(runtime_tools_sup,init,2)}],
    [Life] = [Row || {{odbc_app,_,_,_,_,_},_,Rows} <- Captures,
                     {lifecycle,_,_,_,_} = Row <- Rows],
    #{<<"Modules">> := Direct} =
        json:decode(read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/inputs.json")),
    [Odbc] = [Pin || #{<<"Module">> := <<"odbc_sup">>} = Pin <- Direct],
    {odbc_sup,Image,Digest,_,_,_} = pin(Root,Odbc),
    Payload = {Rejections,{odbc_app,odbc_sup,read(Root,Image),Digest,Life}},
    ok = file:write_file(filename:join(Output,"linked-admission.etf"),
                         term_to_binary(Payload,[{minor_version,2}])).

missing_image(Module,Function,Arity) ->
    Args = lists:duplicate(Arity,{var,1,'_'}),
    Body = [{atom,1,unexpected}],
    Forms = [{attribute,1,module,Module},{attribute,1,export,[{Function,Arity}]},
             {function,1,Function,Arity,[{clause,1,Args,[],Body}]}],
    {ok,Module,Image} = compile:forms(Forms,[binary,deterministic,report_errors]),
    Image.
