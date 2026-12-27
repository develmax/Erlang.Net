%% Cases for records, boolean short circuit, try/throw, dynamic reports
%% and the exported FTP application lifecycle.
control_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    install_report_probe(),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"ControlModules">> := Modules} = json:decode(Plan),
    4 = length(Modules),
    Captures = [control_module(Root,Row) || Row <- Modules],
    19 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Path = filename:join(Output,"control.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[{minor_version,2}])),
    Counts = lists:foldl(fun({Kind,_,_,_,_},Acc) ->
                              maps:update_with(Kind,fun(N) -> N+1 end,1,Acc)
                         end,#{},Cases),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    io:format("~p control modules, ~p calls, ~p exceptions, ~p~n",
              [length(Modules),length(Cases),Errors,Counts]).

control_module(Root,#{<<"Input">> := Input, <<"Closure">> := Graph,
                      <<"Functions">> := Functions}) ->
    {M,Image,Sha,Exports,Imports,_} = pin(Root,Input),
    {M,Bytes,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,[{attribute,_,file,{File,_}}|_]}}]}} =
        beam_lib:chunks(Bytes,[abstract_code]),
    true = list_to_binary(File) =:= maps:get(<<"StackFile">>,Input),
    Deps = [binary_to_atom(D) || D <- maps:get(<<"RequiredModules">>,Graph)],
    Bodies = Functions ++ maps:get(<<"PrivateFunctions">>,Graph),
    Resolved = lists:usort(lists:append([maps:get(<<"RegistryCalls">>,Fun) || Fun <- Bodies])),
    Expected = lists:sort([mfa(M0,F,A) || {M0,F,A} <- Imports,
                           M0 =/= erlang orelse F =:= atom_to_list]),
    Expected = Resolved,
    Cases = lists:append([control_cases(M,F,A) || {F,A} <- Exports]),
    Exports = lists:usort([{F,length(Args)} || {_,_,F,Args,{value,_}} <- Cases]),
    {{M,Image,Sha,Exports,Imports,[]},Deps,Cases}.

control_cases(ftp_app,start,2) ->
    lists:append([[lifecycle(ftp_app,start,Args,ftp_sup),
                   duplicate_start(ftp_app,start,Args,ftp_sup)]
                  || Args <- [[normal,[]],[{takeover,node},[x]],[bad,ignored]]]);
control_cases(snmpa_error,F,2) ->
    [{direct,none,F,[X,X],call(snmpa_error,F,[X,X])} || X <- samples()] ++
        [report_probe(F,Kind,[Action,X])
         || Kind <- [empty,malformed,missing,invalid,handler],
            Action <- [return,throw,exit], X <- samples()];
control_cases(M,F,A) ->
    [{direct,none,F,Args,call(M,F,Args)} || Args <- control_args(M,F,A)].

control_args(ftp_app,stop,1) -> [[X] || X <- samples()];
control_args(erl_bits,_,0) -> [[]];
control_args(erl_bits,as_list,1) ->
    [[X] || X <- [{bittype,integer,1,signed,little},{bittype,a,b,c,d},
                   {bittype,a,b,c},{bittype,a,b,c,d,e},{other,a,b,c,d}|samples()]];
control_args(erl_bits,set_bit_type,2) ->
    Types = [integer,utf8,utf16,utf32,float,binary,bytes,bitstring,bits,big,little,native,
             signed,unsigned,{unit,undefined},{unit,1},{unit,8},{unit,256},{unit,257},
             {unit,0},{unit,-1},{unit,1.0},other],
    [[Size,Ts] || Size <- [default,0,1,all,undefined,{atom,1,undefined},{value,2,undefined}],
                  Ts <- [default,[],[integer|bad],[float,float|bad]|samples()] ++ [[T] || T <- Types]] ++
    [[Size,[A,B]] || Size <- [default,1,all],A <- Types,B <- Types] ++
    [[256,[T,S,E,{unit,U}]] || T <- [integer,float,binary], S <- [signed,unsigned],
                               E <- [little,big,native], U <- [1,8,256]] ++
    [[default,lists:duplicate(2049,integer)]];
control_args(megaco_config_misc,_,A) ->
    Values = [-1 bsl 100,-1,0,1,2,1 bsl 100,0.0,1.5,infinity,false,true,[]],
    case A of
        1 -> [[X] || X <- Values ++ samples()];
        2 -> [[X,Y] || X <- Values,Y <- Values];
        3 -> [[X,Y,Z] || X <- Values,Y <- Values,Z <- Values]
    end.

%% The configured reporter is an external caller choice. Its shared contract
%% reports its own function and arguments verbatim, or raises a throw or exit.
install_report_probe() ->
    M = direct_otp_report_probe,
    Exports = [{user_err,2},{config_err,2}],
    Functions = [begin
        X = {var,1,'X'}, Y = {var,1,'Y'},
        Payload = {tuple,1,[{atom,1,F},X,Y]},
        Raise = fun(K) -> {clause,1,[{atom,1,K}],[],[{call,1,{atom,1,K},[Payload]}]} end,
        Body = {'case',1,X,[Raise(throw),Raise(exit),{clause,1,[{var,1,'_'}],[],[Payload]}]},
        {function,1,F,2,[{clause,1,[X,Y],[],[Body]}]}
    end || {F,2} <- Exports],
    Forms = [{attribute,1,module,M},{attribute,1,export,Exports}|Functions],
    {ok,M,Bytes} = compile:forms(Forms,[binary,deterministic,report_errors]),
    {module,M} = code:load_binary(M,"direct_otp_report_probe.erl",Bytes).

report_probe(F,Kind,Args) ->
    snmp_agent_table = ets:new(snmp_agent_table,[named_table]),
    try
        true = case Kind of
                   empty -> true;
                   malformed -> ets:insert(snmp_agent_table,{error_report_mod,extra,ignored});
                   missing -> ets:insert(snmp_agent_table,{error_report_mod,missing_reporter});
                   invalid -> ets:insert(snmp_agent_table,{error_report_mod,3});
                   handler -> ets:insert(snmp_agent_table,{error_report_mod,direct_otp_report_probe})
               end,
        Result = case call(snmpa_error,F,Args) of
            {value,{'EXIT',{Reason,Frames}}} when Kind =:= missing; Kind =:= invalid ->
                Guest = lists:takewhile(fun({M,_,_,_}) -> M =/= ?MODULE end,Frames),
                [_,{snmpa_error,report_err,3,_}] = Guest,
                {value,{'EXIT',{Reason,Guest}}};
            Other -> Other
        end,
        {report,Kind,F,Args,Result}
    after
        true = ets:delete(snmp_agent_table)
    end.
