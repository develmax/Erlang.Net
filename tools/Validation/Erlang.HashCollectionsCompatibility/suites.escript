#!/usr/bin/env escript
%%! +S 2:2 +SDcpu 1 +SDio 1
-mode(compile).

main([Directory, Module]) ->
    "29" = erlang:system_info(otp_release),
    "17.1.4" = erlang:system_info(version),
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    <<"29.2.1">> = string:trim(element(2,file:read_file(Version))),
    {Target, Sources, Cases, Helpers} = profile(Module),
    Images = [compile_suite(Directory,M,Sha) || {M,Sha} <- Sources],
    Driver = compile_suite(filename:dirname(escript:script_name()),collection_suite,local),
    Support = [begin {M,Bytes,_} = code:get_object_code(M), image(M,Bytes) end || M <- Helpers],
    Rows = [{V,F,collection_suite:run(V,F)} || {V,F} <- Cases],
    Path = filename:join(Directory,Module ++ "-suite.etf"),
    Fixture = {Target,[Driver|Images] ++ Support,Rows},
    ok = file:write_file(Path,term_to_binary(Fixture,[{minor_version,2}])),
    io:format("~p ~p ~p invocations ~ts~n",[element(1,hd(Sources)),Target,length(Rows),Path]).

profile("array") ->
    Sources = [{array_SUITE,<<"928C83773B4D31A4347B68FA9D38AC6BC32CB6818BA71C59A0F7B28081EED14F">>}],
    Cases = [new_test,fix_test,relax_test,resize_test,set_get_test,to_list_test,
             sparse_to_list_test,from_list_test,from_test,shift_test,slice_test,
             prepend_test,append_test,concat_test,to_orddict_test,sparse_to_orddict_test,
             from_orddict_test,map_test,sparse_map_test,foldl_test,sparse_foldl_test,
             foldr_test,sparse_foldr_test,mapfoldl_test,import_export,old_format],
    {array,Sources,[{array,F} || F <- Cases],[]};
profile("sets") ->
    Sources = [{sets_SUITE,<<"E85147E55B73EEA14BD185EE17CBCCC4438CBE10E8B3F9D7F53CF13B516167DA">>},
               {sets_test_lib,<<"65A2667EDF1C923B289535FECB6891DA00B1D152CAB4378E7739087761D5DDD8">>}],
    Cases = [create_1,add_element_1,del_element_1,subtract_empty,subtract_1,
             intersection_1,union_1,is_equal_1,is_subset_1,is_disjoint_1,is_set_1,
             is_empty_1,fold_1,filter_1,map_1,filtermap_1],
    {sets,Sources,[{V,F} || V <- [1,2], F <- Cases],[rand]};
profile("gb_sets") ->
    {sets,Sources,Cases,Helpers} = profile("sets"),
    Extra = [{gb_sets,take_smallest_1},{gb_sets,take_largest_1},{gb_sets,iter_set}],
    {gb_sets,Sources,[{gb_sets,F} || {1,F} <- Cases] ++ Extra,Helpers};
profile(Name) when Name =:= "dict"; Name =:= "gb_trees" ->
    Mod = list_to_atom(Name),
    Sources = [{dict_SUITE,<<"042564EEFCFE54AD573C647B242CCDB75124913C2D45C812932BE4BBBD204890">>},
               {dict_test_lib,<<"5AB5607BDA6AE4B69C46E493E2A3B69A6BEA9496CEA94F744871B12F8D439FF9">>}],
    Cases = [{{Mod,0},create_1}|
             [{{Mod,N},F} || N <- [0,1,16,80,81,87,132,258], F <- [store_1,remove_1]]],
    Extra = case Mod of
        dict -> [];
        gb_trees -> [{{gb_trees,16},iter_tree}]
    end,
    {Mod,Sources,Cases ++ Extra,[rand,code]}.

compile_suite(Directory,Module,Expected) ->
    Source = filename:join(Directory,atom_to_list(Module) ++ ".erl"),
    {ok,Data} = file:read_file(Source),
    Hash = binary:encode_hex(crypto:hash(sha256,Data)),
    true = Expected =:= local orelse Expected =:= Hash,
    {ok,Module,Beam} = compile:file(Source,[binary,export_all,report_errors]),
    {module,Module} = code:load_binary(Module,Source,Beam),
    image(Module,Beam).

image(Module,Beam) ->
    {ok,{Module,[{imports,Imports}]}} = beam_lib:chunks(Beam,[imports]),
    {Module,Beam,lists:usort([M || {M,_,_} <- Imports])}.
