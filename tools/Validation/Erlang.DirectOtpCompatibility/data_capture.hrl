%% The XML data profile uses the same pin, LocT and FunT checks
%% as other generated libraries. Keep the captures separate for replay.
data_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    ok = logger:set_primary_config(level,emergency),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    %% The reader has an independent, traced io_SUITE corpus. Pin it
    %% here too, and keep the original XML packet byte-for-byte stable.
    #{<<"DataModules">> := [Reader|Data]} = json:decode(Plan),
    Modules = [Row || #{<<"Input">> := #{<<"Module">> := M}} = Row <- Data,
                      M =/= <<"xmerl">>, M =/= <<"xmerl_validate">>],
    #{<<"Input">> := #{<<"Module">> := <<"io_lib_fread">>,
                       <<"ImageSha256">> := <<"FCCEF9612CF4F6B27725460F40246B3A513DE05ABDC0427CA715A12F6095AB7B">>},
      <<"Functions">> := [#{<<"Mfa">> := <<"fread/3">>},#{<<"Mfa">> := <<"fread/2">>}]} = Reader,
    9 = length(Modules),
    Captures = [library_process(Root,Row) || Row <- Modules],
    105 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Path = filename:join(Output,"data.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[deterministic,{minor_version,2}])),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    io:format("~p data modules, ~p calls, ~p exceptions~n",
              [length(Modules),length(Cases),Errors]).
