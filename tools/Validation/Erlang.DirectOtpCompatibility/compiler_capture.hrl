%% The compiler utility profile uses the same pin, LocT and FunT checks
%% as other generated libraries. Keep the captures separate for replay.
compiler_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"CompilerModules">> := All} = json:decode(Plan),
    Modules = [M || #{<<"Input">> := #{<<"Module">> := N}} = M <- All, N =:= <<"graph">> orelse N =:= <<"prettypr">>],
    10 = length(All),
    2 = length(Modules),
    Captures = [library_process(Root,Row) || Row <- Modules],
    83 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Path = filename:join(Output,"compiler.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[deterministic,{minor_version,2}])),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    io:format("~p compiler modules, ~p calls, ~p exceptions~n",
              [length(Modules),length(Cases),Errors]).
