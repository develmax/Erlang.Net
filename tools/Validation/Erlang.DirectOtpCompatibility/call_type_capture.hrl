%% Verify every import and select the generated compiler's dependencies
%% together. Full bounds and type tests keep their independent fixtures.
call_type_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"CompilerModules">> := Compiler, <<"LibraryModules">> := Library,
      <<"Modules">> := Standalone} = json:decode(Plan),
    Get = fun(M,Rows) ->
        [Row] = [R || #{<<"Input">> := #{<<"Module">> := Name}} = R <- Rows,
                      Name =:= atom_to_binary(M)],
        Row
    end,
    {{beam_call_types,_,_,Api,_,[]},Dependencies,Tests} =
        Main = library_process(Root,Get(beam_call_types,Compiler),fun call_type_cases/1),
    [{arith_type,2},{types,3},{will_succeed,3}] = Api,
    [beam_bounds,beam_types,erl_bifs,erl_internal,erlang,lists] = Dependencies,
    191 = length(call_type_targets(beam_call_types)),
    Compact = fun(Row) ->
        {{M,_,_,Exports,_,[]} = Pin,Required,Cases} = library_process(Root,Row),
        Payload = [hd([R || {direct,Owner,N,Args,{value,_}} = R <- Cases,
                            M =:= Owner,N =:= F,length(Args) =:= A]) || {F,A} <- Exports],
        {Pin,Required,Payload}
    end,
    {_,[erlang,lists],Bs} = Bounds = Compact(Get(beam_bounds,Library)),
    5 = length(Bs),
    {_,[erlang,erts_internal,lists,maps,ordsets],Ts} = Types = Compact(Get(beam_types,Compiler)),
    28 = length(Ts),
    #{<<"Input">> := Input} = Get(erl_bifs,Standalone),
    {erl_bifs,Image,Sha,BifApi,Imports,_} = pin(Root,Input),
    [{is_exit_bif,3},{is_pure,3},{is_safe,3}] = BifApi,
    Checks = library_calls(erl_bifs,[{is_exit_bif,[erlang,exit,1]},
                                    {is_pure,[erlang,abs,1]},{is_safe,[erlang,is_integer,1]}]),
    Leaf = {{erl_bifs,Image,Sha,BifApi,Imports,[]},[],Checks},
    Path = filename:join(Output,"call-types.etf"),
    ok = filelib:ensure_dir(Path),
    Bytes = term_to_binary([Main,Bounds,Types,Leaf],[deterministic,{minor_version,2}]),
    ok = file:write_file(Path,Bytes),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Tests]),
    io:format("~p call type cases, ~p exceptions and ~p dependency controls~n",
              [length(Tests),Errors,length(Bs) + length(Ts) + length(Checks)]).

%% The optimizer moves lists_zip_types/1 into types/3. The second
%% mixed_arith_types/1 comprehension follows an anonymous callback.
call_type_projections(beam_call_types,Locals) ->
    Expected = lists:sort([<<"-tuple_sizes/1-lc$^0/1-0-/1">>,
                           <<"-types/3-lc$^0/1-3-/1">>,
                           <<"-types/3-lc$^1/1-1-/1">>,
                           <<"-types/3-lc$^2/1-0-/1">>,
                           <<"-mixed_arith_types/1-lc$^0/1-0-/1">>,
                           <<"-mixed_arith_types/1-lc$^2/1-1-/1">>,
                           <<"-lut_list_types/2-lc$^0/1-0-/1">>,
                           <<"-lut_list_types/2-lc$^1/1-1-/1">>,
                           <<"-lists_zipwith_types/2-lc$^0/1-0-/1">>]),
    Expected = [Name || Name <- Locals, binary:match(Name,<<"-lc$">>) =/= nomatch],
    ok;
call_type_projections(_,_) -> ok.
