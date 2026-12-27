#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

main([Directory]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    <<"29.2.1">> = string:trim(element(2,file:read_file(Version))),
    Core = helper(Directory,core_SUITE,<<"E60BA736453060AA7F10C6996F26A2DD4E47325A14C48A8644D6CCE935780056">>),
    Compile = helper(Directory,compile_SUITE,<<"3EBB5D7F3520F3E27C0AF5EE67E53469DD86A970BB93384D55A3BC7BA2F96EDA">>),
    verify(filename:join(Directory,"nif.erl"),<<"9A89E1622BFDCB73675B8E7E61ECCC2035F5B83098E6451F39B93A22AA39E7B5">>),
    Trees = verify(code:which(cerl_trees),<<"8CBD73D3E54AE075D06FC7AE6686874878297813BA17AC2C95A3715B23F680E8">>),
    Cases = nif_cases(Directory) ++ compiler_cases(),
    Path = filename:join(Directory,"cerl-suite.etf"),
    Fixture = {cerl,[image(cerl_trees,Trees),Core,Compile],Cases},
    ok = file:write_file(Path,term_to_binary(Fixture,[{minor_version,2}])),
    io:format("core_SUITE and compile_SUITE ~p helper calls~n",[length(Cases)]).

verify(File,Digest) ->
    {ok,Data} = file:read_file(File),
    Digest = binary:encode_hex(crypto:hash(sha256,Data)),
    Data.

helper(Directory,Module,Digest) ->
    Source = filename:join(Directory,atom_to_list(Module)++".erl"),
    verify(Source,Digest),
    {ok,Module,Beam} = compile:file(Source,[binary,deterministic,report_errors,export_all]),
    {module,Module} = code:load_binary(Module,Source,Beam),
    image(Module,Beam).

image(Module,Beam) ->
    {ok,{Module,[{imports,Imports}]}} = beam_lib:chunks(Beam,[imports]),
    {Module,Beam,lists:usort([M || {M,_,_} <- Imports])}.

run(M,F,A) -> {M,F,A,apply(M,F,A)}.

%% Use the upstream compiler helper to produce genuine Core trees. Only the
%% first-instruction checks execute in the .NET lane, never load_nif.
nif_cases(Directory) ->
    Flags = [[{d,'WITH_ATTRIBUTE'},{d,'WITH_LOAD_NIF'}],[{d,'WITH_LOAD_NIF'}],[]],
    Bodies = [core_SUITE:nif_compile_to_cerl([{data_dir,Directory}],Opts) || Opts <- Flags],
    Cases = [run(core_SUITE,nif_first_instruction_is_nif_start,[F,A,Defs])
        || Defs <- Bodies, {F,A} <- [{init,1},{start,1},{bug0,1},{module_info,0},{module_info,1}]],
    [false,true,false,false,false,true,true,true,true,true,false,false,false,false,false] =
        [X || {_,_,_,X} <- Cases],
    Cases.

compiler_cases() ->
    A = cerl:c_atom(ok),
    Vs = [cerl:c_var(Name) || Name <- [17,'17','X','_A','_Xname','_X17']],
    [Number,Digits,X|_] = Vs,
    Ps = [cerl:ann_c_map_pair([],cerl:ann_c_atom([compiler_generated],assoc),V,A) || V <- Vs],
    Ms = [cerl:ann_c_map([],X,[Pair]) || Pair <- Ps],
    Nodes = [cerl:c_values(Vs),cerl:c_let([X],A,cerl:c_tuple(Vs)),
             cerl:c_fun(Vs,cerl:c_call(A,A,Vs)),cerl:c_map_pattern(Ps)],
    [run(compile_SUITE,map_var,[V]) || V <- [A|Vs]] ++
    [run(compile_SUITE,diff_var,[V,W]) || V <- Vs, W <- Vs] ++
    [run(compile_SUITE,diff_map,[M,N]) || M <- Ms, N <- Ms] ++
    [run(compile_SUITE,remove_compiler_gen,[M]) || M <- Ms] ++
    [run(compile_SUITE,remove_compiler_gen_1,[P]) || P <- Ps] ++
    [run(compile_SUITE,diff,[A1,A2]) || {A1,A2} <-
        [{Number,Digits},{X,Number},{hd(Ms),lists:last(Ms)},{Vs,lists:reverse(Vs)},
         {cerl:c_tuple(Vs),cerl:c_tuple(lists:reverse(Vs))}]] ++
    [run(compile_SUITE,undo_var_translation,[Node]) || Node <- Nodes].
