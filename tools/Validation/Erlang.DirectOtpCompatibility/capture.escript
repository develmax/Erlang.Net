#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

%% Only the validation step executes OTP. The checked-in C# emitter has
%% its own Erlang scanner, preprocessor, linter and callback expansion.
-include("linked_capture.hrl").
-include("traversal_capture.hrl").
-include("control_capture.hrl").
-include("service_capture.hrl").
-include("server_capture.hrl").
-include("manager_capture.hrl").
-include("library_capture.hrl").
-include("compiler_capture.hrl").
-include("map_transport_capture.hrl").
-include("types_capture.hrl").
-include("assembler_capture.hrl").
-include("sharing_capture.hrl").
-include("ssa_capture.hrl").
-include("ssa_cases.hrl").
-include("call_type_capture.hrl").
-include("call_type_cases.hrl").
-include("annotation_capture.hrl").
-include("utility_capture.hrl").
-include("language_capture.hrl").
-include("language_literal_cases.hrl").
-include("data_capture.hrl").
-include("xml_export_capture.hrl").
-include("xml_export_cases.hrl").
-include("xml_validation_cases.hrl").
-include("xmerl_ucs_capture.hrl").
-include("xmerl_lib_cases.hrl").
-include("xmerl_render_cases.hrl").
-include("xmerl_uri_cases.hrl").
-include("xmerl_xpath_cases.hrl").
-include("prettypr_capture.hrl").
-include("graph_capture.hrl").
-include("monitor_capture.hrl").
-include("key_capture.hrl").

main([Root,Output,"--language"]) ->
    language_capture(Root,Output);
main([Root,Output,"--utilities"]) ->
    utility_capture(Root,Output);
main([Root,Output,"--annotations"]) ->
    annotation_capture(Root,Output);
main([Root,Output,"--map-transport"]) ->
    map_transport_capture(Root,Output);
main([Root,Output,"--xml-export"]) ->
    xml_export_capture(Root,Output);
main([Root,Output,"--data"]) ->
    data_capture(Root,Output);
main([Root,Output,"--sharing"]) ->
    sharing_capture(Root,Output);
main([Root,Output,"--call-types"]) ->
    call_type_capture(Root,Output);
main([Root,Output,"--ssa"]) ->
    ssa_capture(Root,Output);
main([Root,Output,"--assembler"]) ->
    assembler_capture(Root,Output);
main([Root,Output,"--types"]) ->
    types_capture(Root,Output);
main([Root,Output,"--compiler"]) ->
    compiler_capture(Root,Output);
main([Root,Output,"--library"]) ->
    library_capture(Root,Output);
main([Root,Output,"--manager"]) ->
    manager_capture(Root,Output);
main([Root,Output,"--monitor"]) ->
    monitor_capture(Root,Output);
main([Root,Output,"--server"]) ->
    server_capture(Root,Output);
main([Root,Output,"--tails"]) ->
    tails_capture(Root,Output);
main([Root,Output,"--prefix"]) ->
    prefix_capture(Root,Output);
main([Root,Output,"--keys"]) ->
    key_capture(Root,Output);
main([Root,Output,"--service"]) ->
    service_capture(Root,Output);
main([Root,Output,"--control"]) ->
    control_capture(Root,Output);
main([Root,Output,"--traversal"]) ->
    traversal_capture(Root,Output);
main([Root,Output,"--linked"]) ->
    linked_capture(Root,Output);
main([Root,Output]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    erlang:system_flag(backtrace_depth,32),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/inputs.json"),
    #{<<"Otp">> := <<"29.2.1">>, <<"Modules">> := Pins} = json:decode(Plan),
    Input = [pin(Root,P) || P <- Pins],
    28 = length(Input),
    Exports = lists:sort([{M,F,A} || {M,_,_,Es,_,_} <- Input, {F,A} <- Es]),
    43 = length(Exports),
    true = length(Exports) =:= length(lists:usort(Exports)),
    Captures = [capture(I) || I <- Input],
    {Client,Deps,Rows} = consumer(Exports, Captures),
    Consumer = {Client,Deps,Rows,compiler_cases(Root,Output)},
    File = filename:join(Output,"direct-otp.etf"),
    ok = filelib:ensure_dir(File),
    ok = file:write_file(File,term_to_binary(Captures,[{minor_version,2}])),
    ok = file:write_file(filename:join(Output,"consumer.etf"),term_to_binary(Consumer,[{minor_version,2}])),
    Count = lists:sum([length(Cases) || {_,_,_,_,_,Cases} <- Captures]),
    io:format("~p modules, ~p entries, ~p calls and ~p connected calls~n",
              [length(Input),length(Exports),Count,length(element(3,Consumer))]).

read(Root,Relative) ->
    {ok,Bin} = file:read_file(filename:join(Root,Relative)),
    Bin.

hash(Bin) -> binary:encode_hex(crypto:hash(sha256,Bin)).

pin(Root,#{<<"Module">> := Name, <<"Source">> := Source, <<"Sha256">> := Sha,
           <<"Image">> := Image, <<"ImageSha256">> := ImageSha, <<"Headers">> := Headers,
           <<"Exports">> := Names, <<"Imports">> := Calls}) ->
    Module = binary_to_atom(Name),
    Sha = hash(read(Root,Source)),
    ImageSha = hash(read(Root,Image)),
    lists:foreach(fun(#{<<"Source">> := Path, <<"Sha256">> := Digest}) ->
                        Digest = hash(read(Root,Path))
                  end,Headers),
    {module,Module} = code:ensure_loaded(Module),
    {Module,Bytes,_} = code:get_object_code(Module),
    ImageSha = hash(Bytes),
    {ok,{Module,[{exports,Es},{imports,Is}]}} = beam_lib:chunks(Bytes,[exports,imports]),
    Actual = lists:sort(Es -- [{module_info,0},{module_info,1}]),
    Actual = lists:sort(Module:module_info(exports) -- [{module_info,0},{module_info,1}]),
    true = lists:sort(Names) =:= lists:sort([fa(F,A) || {F,A} <- Actual]),
    true = lists:sort(Calls) =:= lists:sort([mfa(M,F,A) || {M,F,A} <- Is]),
    {Module,binary_to_list(Image),binary_to_list(ImageSha),Actual,lists:sort(Is),filename:join(Root,binary_to_list(Source))}.

fa(F,A) -> iolist_to_binary([atom_to_binary(F),"/",integer_to_binary(A)]).
mfa(M,F,A) -> iolist_to_binary([atom_to_binary(M),":",fa(F,A)]).

capture({Module,Image,Hash,Exports,Imports,Source}) ->
    Inputs = lists:append([cases(Module,F,A,Source) || {F,A} <- Exports]),
    Cases = [{F,Args,call(Module,F,Args)} || {F,Args} <- Inputs],
    Exports = lists:usort([{F,length(A)} || {F,A,{value,_}} <- Cases]),
    {Module,Image,Hash,Exports,Imports,Cases}.

call(M,F,Args) ->
    try apply(M,F,Args) of
        Value -> {value,Value}
    catch Class:Reason:Stack ->
        Guest = lists:takewhile(fun({Owner,_,_,_}) -> Owner =/= ?MODULE end,Stack),
        true = Guest =/= [],
        {exception,Class,Reason,Guest}
    end.

cases(M,F,A,Source) ->
    Args = specific(M,F,A,Source) ++ [lists:duplicate(A,X) || X <- samples()],
    [{F,Values} || Values <- lists:uniq(Args)].

samples() ->
    [ok, false, undefined, 0, 1, -1, 1.0, -0.0, 1 bsl 130, <<>>, <<2:3>>, <<"text">>,
     [], [x], [a|b], [a,b], {}, {x,1.0}, #{0 => a, 0.0 => b}].

specific(_,behaviour_info,1,_) -> [[callbacks],[optional_callbacks],[unknown],[<<"callbacks">>]];
specific(beam_opcodes,format_number,0,_) -> [[]];
specific(beam_opcodes,opname,1,_) -> [[N] || N <- lists:seq(-2,194)] ++ [[2.0],[16#ffffffff]];
specific(beam_opcodes,opcode,2,Source) ->
    Pairs = [tuple_to_list(beam_opcodes:opname(N)) || N <- lists:seq(1,191)],
    Pairs ++ [[Name,Arity+1] || [Name,Arity] <- Pairs] ++
        [[Name,float(Arity)] || [Name,Arity] <- Pairs] ++ literal_heads(Source,opcode);
specific(erl_bifs,_F,3,Source) ->
    Heads = lists:append([literal_heads(Source,F) || F <- [is_safe,is_pure,is_exit_bif]]),
    Heads ++ [[M,Name,A+1] || [M,Name,A] <- Heads] ++
        [[M,Name,float(A)] || [M,Name,A] <- Heads] ++
        [[other,Name,A] || [_,Name,A] <- Heads];
specific(xmerl_text,'#root#',4,_) -> [[X,#{attr=>1},[],doc] || X <- samples()];
specific(xmerl_text,'#element#',5,_) -> [[tag,X,[attr],[parent],element] || X <- samples()];
specific(odbc_sup,init,1,_) -> [[[Name]] || Name <- samples()];
specific(M,_,A,_) when M =:= snmpa_net_if_filter; M =:= snmpm_net_if_filter ->
    [[X,Y|lists:duplicate(A-2,pdu)] || X <- [udp,42,{},[]], Y <- [addr,0,17.0,1 bsl 80,<<>>]];
specific(_,_,_,_) -> [].

literal_heads(Source,Fn) ->
    {ok,Forms} = epp:parse_file(Source,[],[]),
    [Clauses] = [Cs || {function,_,F,_,Cs} <- Forms, F =:= Fn],
    [[erl_parse:normalise(P) || P <- Ps] || {clause,_,Ps,[],_} <- Clauses,
        lists:all(fun({T,_,_}) -> T =:= atom orelse T =:= integer end,Ps)].

%% A separate BEAM image makes an explicit non-tail remote call to every
%% public MFA. Its import table must cover the exact selected graph.
consumer(Exports,Captures) ->
    M = direct_otp_consumer,
    Lines = [consumer_clause(Entry,Line) || {Line,Entry} <- lists:enumerate(3,Exports)],
    Forms = [{attribute,1,file,{"direct_otp_consumer.erl",1}},
             {attribute,1,module,M},{attribute,2,export,[{invoke,3}]},
             {function,3,invoke,3,Lines}],
    {ok,M,Image} = compile:forms(Forms,[deterministic,binary,report_errors]),
    {ok,{M,[{imports,Imports}]}} = beam_lib:chunks(Image,[imports]),
    Exports = lists:sort(Imports -- [{erlang,get_module_info,1},{erlang,get_module_info,2}]),
    {module,M} = code:load_binary(M,"direct_otp_consumer.erl",Image),
    Tests = lists:append([connected_rows(Entry,Captures) || Entry <- Exports]),
    {Image,lists:usort([Owner || {Owner,_,_} <- Exports]),Tests}.

consumer_clause({M,F,A},L) ->
    Vars = [{var,L,list_to_atom("A" ++ integer_to_list(N))} || N <- lists:seq(1,A)],
    List = lists:foldr(fun(V,T) -> {cons,L,V,T} end,{nil,L},Vars),
    Remote = {remote,L,{atom,L,M},{atom,L,F}},
    Body = {tuple,L,[{atom,L,checked},{call,L,Remote,Vars}]},
    {clause,L,[{atom,L,M},{atom,L,F},List],[],[Body]}.

connected_rows({M,F,A},Captures) ->
    {M,_,_,_,_,Rows} = lists:keyfind(M,1,Captures),
    Matches = [{Args,element(1,Expected)} || {Fn,Args,Expected} <- Rows, Fn =:= F, length(Args) =:= A],
    Success = lists:keyfind(value,2,Matches),
    true = Success =/= false,
    Picks = [Success,lists:keyfind(exception,2,Matches)],
    [{M,F,Args,call(direct_otp_consumer,invoke,[M,F,Args])} || {Args,_} <- Picks].

%% Unchanged compiler release modules plus the original compiler test
%% module, compiled with helper exports. Only these entry points are run.
compiler_cases(Root,Output) ->
    Compiler = filename:join(Root,"src/Otp/Original/Development/Erlang.Otp.Compiler.Beam/Otp"),
    Will = [{will_succeed,[erlang,F,lists:duplicate(A,any)]}
            || {F,A} <- [{is_list,1},{is_binary,1},{error,1},{throw,1},{exit,1},{error,2}]],
    Compute = [{eval_instr,[{b_set,#{},none,{bif,Op},[{b_literal,X} || X <- Args]}]}
               || {Op,Args} <- [{'+',[1,2]},{abs,[-1]},{self,[0]},
                                 {element,[1,{}]},{is_list,[[]]},{'div',[7,0]}]],
    DebugSource = filename:join(Output,"beam_debug_info_SUITE.erl"),
    <<"8BB9B44EBBAE11E7F74090A3EE9C7A27412AC5E07EF63EA9A98C5F73F56F69D4">> =
        hash(read(Output,"beam_debug_info_SUITE.erl")),
    {ok,beam_debug_info_SUITE,Debug} = compile:file(DebugSource,
        [{i,filename:join(Compiler,"src")},binary,deterministic,export_all,report_errors]),
    {module,beam_debug_info_SUITE} = code:load_binary(beam_debug_info_SUITE,DebugSource,Debug),
    ok = file:write_file(filename:join(Output,"beam_debug_info_SUITE.beam"),Debug),
    %% OTP supplies the oracle from the complete suite. Limit only the exports
    %% used on .NET so the compiler removes unrelated smoke-test functions.
    {ok,Forms} = epp:parse_file(DebugSource,
        [{includes,[filename:join(Compiler,"src")]},{deterministic,true}]),
    Focus = [case Form of
                {attribute,L,export,_} -> {attribute,L,export,[{decode_entry,3},{decode_entries,3}]};
                _ -> Form
             end || Form <- Forms],
    {ok,beam_debug_info_SUITE,Selected} = compile:forms(Focus,[binary,deterministic,report_errors]),
    {ok,{beam_debug_info_SUITE,[{exports,DebugApi}]}} = beam_lib:chunks(Selected,[exports]),
    [{decode_entries,3},{decode_entry,3}] = lists:sort(DebugApi -- [{module_info,0},{module_info,1}]),
    Atoms = #{1 => entry,2 => fn},
    Call = beam_opcodes:opcode(call,2),
    DebugInputs = [<<Call,0,2>>,<<Call,0,16#12>>,<<Call,0,16#90>>,
                   <<Call,16,23,0>>,<<Call,32,23,48,16,18,34>>],
    Decode = [{decode_entry,[Binary,#{},Atoms]} || Binary <- DebugInputs]
        ++ [{decode_entries,[iolist_to_binary(DebugInputs),#{},Atoms]}],
    [release(Compiler,beam_call_types,Will),release(Compiler,beam_ssa,Compute),
     compiler_fixture(beam_debug_info_SUITE,Selected,Decode)].

release(Compiler,Module,Inputs) ->
    {Module,Image,_} = code:get_object_code(Module),
    Image = read(Compiler,"ebin/" ++ atom_to_list(Module) ++ ".beam"),
    compiler_fixture(Module,Image,Inputs).

compiler_fixture(Module,Image,Inputs) ->
    {ok,{Module,[{imports,Imports}]}} = beam_lib:chunks(Image,[imports]),
    true = lists:any(fun({M,_,_}) -> M =:= beam_opcodes orelse M =:= erl_bifs end,Imports),
    Cases = [{Module,F,Args,{value,apply(Module,F,Args)}} || {F,Args} <- Inputs],
    {Module,Image,lists:usort([M || {M,_,_} <- Imports]),Cases}.
