#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).
-include("core_fixtures.hrl").

main([Directory]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    <<"29.2.1">> = string:trim(element(2,file:read_file(Version))),
    erlang:system_flag(backtrace_depth,32),
    Source = filename:join(Directory,"compile_SUITE.erl"),
    {ok,Data} = file:read_file(Source),
    <<"3EBB5D7F3520F3E27C0AF5EE67E53469DD86A970BB93384D55A3BC7BA2F96EDA">> =
        binary:encode_hex(crypto:hash(sha256,Data)),
    {ok,compile_SUITE,Image} = compile:file(Source,[binary,deterministic,export_all,report_errors]),
    {module,compile_SUITE} = code:load_binary(compile_SUITE,Source,Image),
    {ok,{compile_SUITE,[{imports,Imports}]}} = beam_lib:chunks(Image,[imports]),
    Helper = {compile_SUITE,Image,lists:usort([M || {M,_,_} <- Imports])},
    A = cerl:c_atom(ok),
    Vs = [cerl:c_var(Name) || Name <- [17,'17','X','_A','_Xname','_X17']],
    [_,_,X|_] = Vs,
    Ps = [cerl:ann_c_map_pair([],cerl:ann_c_atom([compiler_generated],assoc),V,A) || V <- Vs],
    Trees = [cerl:c_values(Vs),cerl:c_let([X],A,cerl:c_tuple(Vs)),
             cerl:c_fun(Vs,cerl:c_call(A,A,Vs)),cerl:c_map_pattern(Ps)],
    Cases = [{compile_SUITE,undo_var_translation,[Tree],{value,compile_SUITE:undo_var_translation(Tree)}} || Tree <- Trees],
    Path = filename:join(Directory,"core-suite.etf"),
    Fixture = {cerl_trees,[Helper],Cases},
    ok = file:write_file(Path,term_to_binary(Fixture,[{minor_version,2}])),
    io:format("compile_SUITE ~p tree helper calls~n",[length(Cases)]),
    fold_cases(Directory).

%% Load a distinct fixture module, leaving the running OTP compiler intact.
%% Only the module attribute changes. The helper bodies retain OTP source.
fold_cases(Directory) ->
    File = filename:join(Directory,"sys_core_fold.erl"),
    {ok,Source} = file:read_file(File),
    <<"195B0C5C661EF3F7F4FF63B32CEF338067FDDF2B45539AA800AA0C2F35B93844">> =
        binary:encode_hex(crypto:hash(sha256,Source)),
    {ok,Header} = file:read_file(filename:join(Directory,"core_parse.hrl")),
    <<"D990CA44736908B7C418051758BC94040636DB6C55567A764548866623F6E16A">> =
        binary:encode_hex(crypto:hash(sha256,Header)),
    {ok,Forms} = epp:parse_file(File,[{includes,[Directory]},{deterministic,true}]),
    Renamed = [case Form of
                   {attribute,Line,module,sys_core_fold} -> {attribute,Line,module,core_fold_fixture};
                   _ -> Form
               end || Form <- Forms],
    {ok,core_fold_fixture,Image} = compile:forms(Renamed,[binary,deterministic,export_all,report_errors]),
    ok = verify_tail(Image),
    {module,core_fold_fixture} = code:load_binary(core_fold_fixture,File,Image),
    {ok,{core_fold_fixture,[{imports,Imports}]}} = beam_lib:chunks(Image,[imports]),
    Helper = {core_fold_fixture,Image,lists:usort([M || {M,_,_} <- Imports])},
    {Expr,Native,Clauses} = native_record(Directory),
    Cases = [{cerl:clause_pats(C),C,[],[]} || C <- Clauses],
    V = cerl:c_var(x),
    I = cerl:c_int(4),
    Bits = cerl:abstract(<<1:1>>),
    Binary = cerl:c_binary([]),
    VarCase = [{[V],cerl:c_clause([V],I),[],[]}],
    BinaryCase = [{[Binary],cerl:c_clause([Binary],I),[],[]}],
    Inputs = [{will_match,[I,[V]]},
              {will_match,[cerl:c_values([I,V]),[V,V]]},
              {will_match,[I,[cerl:c_alias(V,I)]]},
              {will_match,[Bits,[Binary]]},
              {will_match,[any,[Native]]},
              {case_will_var_match,[Cases]},
              {case_will_var_match,[VarCase]},
              {case_opt_nomatch,[Expr,Cases,true]},
              {case_opt_nomatch,[any,Cases,true]},
              {case_opt_nomatch,[I,Cases,true]},
              {case_opt_lit,[I,VarCase]},
              {case_opt_lit,[Bits,BinaryCase]}],
    %% Reach both sides of the optimized trim join in opt_lc_body_1/3.
    %% These two cases test the BEAM validator independently of clause matching.
    Failures = [{opt_lc_body_1,[Node,V,I]} || Node <- [I,cerl:c_apply(V,[cerl:c_nil()])]],
    Results = [{core_fold_fixture,F,Args,helper_result(F,Args)} || {F,Args} <- Inputs ++ Failures],
    [_] = core_fold_fixture:case_opt_nomatch(Expr,Cases,true),
    Path = filename:join(Directory,"clauses-suite.etf"),
    Fixture = {cerl_clauses,[Helper],Results},
    ok = file:write_file(Path,term_to_binary(Fixture,[{minor_version,2}])),
    io:format("sys_core_fold ~p clause calls ~p exception joins~n",[length(Inputs),length(Failures)]).

helper_result(opt_lc_body_1,Args) ->
    try apply(core_fold_fixture,opt_lc_body_1,Args) of
        _ -> error(expected_throw)
    catch throw:impossible:Trace ->
        [{core_fold_fixture,opt_lc_body_1,3,Location}=Top|_] = Trace,
        2265 = proplists:get_value(line,Location),
        {exception,throw,impossible,[Top]}
    end;
helper_result(F,Args) ->
    {value,apply(core_fold_fixture,F,Args)}.


%% Check the emitted instruction shape as well as executing both branches.
%% The optimized helper has one trimmed path to the same throwing suffix.
verify_tail(Image) ->
    {beam_file,core_fold_fixture,_,_,_,Functions} = beam_disasm:file(Image),
    [Instructions] = [Body || {function,opt_lc_body_1,3,_,Body} <- Functions],
    [{call_ext_last,1,{extfunc,erlang,throw,1},4},
     {line,[{location,"sys_core_fold.erl",2265}]},
     {move,{atom,impossible},{x,0}},
     {label,Join}|_] = lists:reverse(Instructions),
    [{trim,1,3},
     {call_ext,1,{extfunc,cerl,list_length,1}},
     {test,is_eq_exact,{f,Join},[{x,0},{integer,1}]}|_] =
        lists:dropwhile(fun(I) -> I =/= {trim,1,3} end,Instructions),
    true = lists:member({test,is_tagged_tuple,{f,Join},[{x,0},4,{atom,c_apply}]},Instructions),
    ok.
