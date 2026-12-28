# Direct OTP dependency closure and source admission

The version is OTP 29.2.1 at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`.

The registry and generated manifests supply actual declared MFAs. The first scenario adds the generated manifest to strict startup selections. The second assumes full exports of any pending collections and Core Erlang ports. A wave contains every component whose remaining imports can be supplied by earlier waves or its own members. An external missing MFA blocks its entire component and every importer. A successful static closure leaves dynamic calls, callbacks, runtime services and error handling unverified.

## Static counts

| Scenario | Candidate modules | Reachable modules | Public MFAs | Waves | Closed cycles | All cycles |
| --- | --- | --- | --- | --- | --- | --- |
| Strict plus generated | 1104 | 66 | 1382 | 3 | 0 | 35 |
| With collections and Core | 1100 | 68 | 1302 | 3 | 0 | 35 |

The inventory includes 54 partial registrations and 48 strict startup selections. The strict count excludes application_controller, code, dets, erl_ddll, erts_debug, io.

Every generated source path and digest and the paired image path and digest match the inventory. After deduplication, 165 module names contribute strict selections, generated exports or explicit assumptions.

The additional assumptions cover cerl, cerl_clauses, cerl_trees, sofs.

## Dependency order

Downstream counts include every later component whose closure uses that component. Those counts overlap. Runtime review flags come from source forms and explicit imports.

| Wave | Modules | Public MFAs | Requires | Downstream MFAs | Runtime review flags |
| --- | --- | --- | --- | --- | --- |
| 1 | xmerl_ucs | 31 | — | 83 | — |
| 1 | beam_types | 28 | — | 31 | external_fun_reference, fun_variable |
| 1 | megaco_binary_encoder_lib | 10 | — | 30 | dynamic_remote |
| 1 | megaco_erl_dist_encoder_mc | 4 | — | 11 | behaviour |
| 1 | beam_ssa | 36 | — | 4 | erlang:apply/3, fun_variable |
| 1 | log_mf_h | 8 | — | 4 | behaviour, fun_variable |
| 1 | megaco_binary_term_id_gen | 4 | — | 2 | — |
| 1 | beam_ssa_ss | 19 | — | 1 | external_fun_reference |
| 1 | ssl_cipher_format | 7 | — | 0 | — |
| 1 | asn1ct_name | 7 | — | 0 | erlang:spawn_link/1, receive |
| 1 | megaco_text_scanner | 2 | — | 0 | — |
| 1 | trace | 11 | — | 0 | dynamic_remote |
| 1 | megaco_monitor | 34 | — | 0 | behaviour, erlang:apply/3, erlang:spawn/3 |
| 1 | pubkey_policy_tree | 16 | — | 0 | fun_variable |
| 1 | ssl_dh_groups | 13 | — | 0 | — |
| 1 | erts_code_purger | 6 | — | 0 | erlang:apply/2, receive |
| 1 | pubkey_translation | 2 | — | 0 | — |
| 1 | ssl_srp_primes | 2 | — | 0 | — |
| 1 | xmerl_uri | 2 | — | 0 | — |
| 1 | megaco_pretty_text_encoder_v2 | 8 | — | 0 | computed_function, fun_variable |
| 1 | megaco_compact_text_encoder_v1 | 7 | — | 0 | computed_function, fun_variable |
| 1 | megaco_compact_text_encoder_v2 | 7 | — | 0 | computed_function, fun_variable |
| 1 | megaco_compact_text_encoder_v3 | 7 | — | 0 | computed_function, fun_variable |
| 1 | megaco_pretty_text_encoder_v1 | 7 | — | 0 | computed_function, fun_variable |
| 1 | megaco_pretty_text_encoder_v3 | 7 | — | 0 | computed_function, fun_variable |
| 1 | ftp_progress | 4 | — | 0 | dynamic_remote, erlang:spawn_link/3, receive |
| 1 | tls_bloom_filter | 4 | — | 0 | — |
| 1 | asn1ct_rtt | 3 | — | 0 | — |
| 1 | megaco_sdp | 3 | — | 0 | fun_variable |
| 1 | io_lib_fread | 2 | — | 0 | — |
| 1 | dialyzer_clean_core | 1 | — | 0 | — |
| 1 | dialyzer_dep | 1 | — | 0 | — |
| 1 | prim_eval | 1 | — | 0 | — |
| 1 | megaco_per_media_gateway_control_v3 | 268 | — | 0 | fun_variable |
| 1 | megaco_per_media_gateway_control_v2 | 254 | — | 0 | fun_variable |
| 1 | megaco_per_media_gateway_control_v1 | 220 | — | 0 | fun_variable |
| 1 | RFC5639 | 23 | — | 0 | — |
| 1 | json | 23 | — | 0 | computed_function, fun_variable |
| 1 | raw_file_io_compressed | 19 | — | 0 | — |
| 1 | versions | 8 | — | 0 | — |
| 1 | KEMAlgorithmInformation-2023 | 6 | — | 0 | — |
| 1 | PKIX-CommonTypes-2009 | 6 | — | 0 | — |
| 1 | instrument | 4 | — | 0 | external_fun_reference, fun_variable, receive |
| 1 | inets_app | 2 | — | 0 | behaviour |
| 1 | ssl_app | 2 | — | 0 | behaviour, external_fun_reference |
| 1 | erts_dirty_process_signal_handler | 1 | — | 0 | receive |
| 1 | sys_core_prepare | 1 | — | 0 | — |
| 2 | xmerl_lib | 41 | xmerl_ucs | 42 | fun_variable |
| 2 | beam_call_types | 3 | beam_types | 1 | fun_variable |
| 2 | beam_dict | 24 | beam_types | 0 | — |
| 2 | megaco_binary_term_id | 2 | megaco_binary_term_id_gen | 0 | — |
| 2 | beam_ssa_alias | 1 | beam_ssa, beam_ssa_ss, beam_types | 0 | external_fun_reference, fun_variable |
| 2 | beam_ssa_dead | 1 | beam_ssa, beam_types | 0 | dynamic_remote, erlang:apply/3 |
| 2 | megaco_erl_dist_encoder | 11 | megaco_erl_dist_encoder_mc | 0 | behaviour, dynamic_remote |
| 2 | megaco_ber_encoder | 10 | megaco_binary_encoder_lib | 0 | behaviour |
| 2 | megaco_binary_encoder | 10 | megaco_binary_encoder_lib | 0 | behaviour |
| 2 | megaco_per_encoder | 10 | megaco_binary_encoder_lib | 0 | behaviour |
| 2 | sasl | 4 | log_mf_h | 0 | behaviour, external_fun_reference |
| 2 | beam_ssa_destructive_update | 1 | beam_ssa, beam_types | 0 | fun_variable |
| 3 | xmerl | 10 | xmerl_lib | 0 | dynamic_remote, erlang:apply/3 |
| 3 | xmerl_xpath_scan | 2 | xmerl_lib | 0 | — |
| 3 | xmerl_validate | 1 | xmerl_lib | 0 | fun_variable |
| 3 | xmerl_html | 7 | xmerl_lib | 0 | — |
| 3 | xmerl_otpsgml | 6 | xmerl_lib | 0 | — |
| 3 | xmerl_xml | 6 | xmerl_lib | 0 | — |
| 3 | xmerl_sgml | 5 | xmerl_lib | 0 | — |
| 3 | xmerl_xml_indent | 5 | xmerl_lib | 0 | — |
| 3 | beam_ssa_throw | 1 | beam_call_types, beam_ssa, beam_types | 0 | — |

## First source rejections

Each candidate uses the same input validation, source reader and compiler emitter as the build. A fresh emitter runs per module. Emitted source has passed this step only. The controls must reproduce their release source hashes. Conditional includes, optimized callback names and compiler-generated aliases can require reviewed input pins.

The controls cover graph, prettypr.

| Stage | First tag or category | Modules | Public MFAs | Candidates |
| --- | --- | --- | --- | --- |
| Source | source path | 4 | 745 | asn1ct_rtt, megaco_per_media_gateway_control_v1, megaco_per_media_gateway_control_v2, megaco_per_media_gateway_control_v3 |
| Source | attribute dialyzer | 9 | 100 | beam_dict, json, megaco_binary_encoder_lib, megaco_compact_text_encoder_v1, megaco_compact_text_encoder_v2, megaco_compact_text_encoder_v3, megaco_pretty_text_encoder_v1, megaco_pretty_text_encoder_v2, megaco_pretty_text_encoder_v3 |
| Source | attribute compile | 6 | 83 | beam_ssa_ss, log_mf_h, megaco_erl_dist_encoder, megaco_sdp, trace, xmerl_ucs |
| Emission | lc | 3 | 81 | beam_ssa, megaco_erl_dist_encoder_mc, xmerl_lib |
| Emission | unclassified form | 4 | 39 | beam_ssa_dead, io_lib_fread, megaco_binary_term_id, megaco_monitor |
| Source | attribute import | 5 | 29 | xmerl_html, xmerl_otpsgml, xmerl_sgml, xmerl_xml, xmerl_xml_indent |
| Emission | maybe | 1 | 28 | beam_types |
| Emission | unapproved import megaco_binary_encoder_lib:version_of/4 | 2 | 20 | megaco_ber_encoder, megaco_per_encoder |
| Emission | unapproved import erlang:make_ref/0 | 1 | 19 | raw_file_io_compressed |
| Emission | unapproved import megaco_binary_encoder_lib:encode_message/5 | 1 | 10 | megaco_binary_encoder |
| Emission | unapproved import xmerl_lib:expand_content/1 | 1 | 10 | xmerl |
| Emission | bin | 1 | 8 | versions |
| Input | source or callback pins | 1 | 7 | asn1ct_name |
| Emission | unapproved import erlang:register/2 | 1 | 6 | erts_code_purger |
| Emission | char | 2 | 4 | xmerl_uri, xmerl_xpath_scan |
| Emission | fun | 1 | 4 | sasl |
| Emission | unapproved import erlang:spawn_link/3 | 1 | 4 | ftp_progress |
| Emission | unapproved import erts_internal:no_aux_work_threads/0 | 1 | 4 | instrument |
| Emission | unapproved import lists:sum/1 | 1 | 4 | megaco_binary_term_id_gen |
| Emission | op - | 1 | 3 | beam_call_types |
| Emission | call | 1 | 2 | megaco_text_scanner |
| Emission | unapproved import cerl:type/1 | 2 | 2 | dialyzer_clean_core, dialyzer_dep |
| Emission | unapproved import inets_sup:start_link/0 | 1 | 2 | inets_app |
| Emission | atom | 1 | 1 | beam_ssa_destructive_update |
| Emission | mc | 1 | 1 | beam_ssa_alias |
| Emission | receive | 1 | 1 | erts_dirty_process_signal_handler |
| Emission | try | 1 | 1 | xmerl_validate |
| Emission | unapproved import cerl_trees:next_free_variable_name/1 | 1 | 1 | sys_core_prepare |
| Emission | unapproved import erlang:nif_error/1 | 1 | 1 | prim_eval |
| Emission | unapproved import gb_sets:singleton/1 | 1 | 1 | beam_ssa_throw |

| Candidate | Wave | Public MFAs | Stage | Tag | Line | First diagnostic or generated SHA-256 |
| --- | --- | --- | --- | --- | --- | --- |
| asn1ct_name | 1 | 7 | Input | source or callback pins | — | Direct OTP inputs must match the reviewed tag and source list. |
| asn1ct_rtt | 1 | 3 | Source | source path | — | Unexpected direct OTP source input: asn1ct_rtt |
| beam_call_types | 2 | 3 | Emission | op - | 72 | Unsupported direct OTP form: {op,{72,39},-,{integer,{72,40},1}} |
| beam_dict | 2 | 24 | Source | attribute dialyzer | 186 | Unsupported direct OTP form: beam_dict {attribute,{186,2},dialyzer,{no_improper_lists,{literal,2}}} |
| beam_ssa | 1 | 36 | Emission | lc | 367 | Unsupported direct OTP form: {lc,{367,10},{tuple,{367,11},[{var,{367,12},S},{var,{367,14},L}]},[{m_generate,{367,29},{map_field_exact,{367,22},{var,{367,20},L},{var,{367,25},Blk}},{var,{367,32},Blocks}},{generate,{368,22},{var,{368,20},S},{call,{368,25},{atom,{368,25},successors},[{var,{...,...},Blk}]}}]} |
| beam_ssa_alias | 2 | 1 | Emission | mc | 117 | Unsupported direct OTP form: {mc,{117,18},{map_field_assoc,{117,22},{var,{117,21},F},{call,{117,24},{atom,{117,24},expand_record_update},[{var,{117,45},OptSt}]}},[{m_generate,{117,64},{map_field_exact,{117,56},{var,{117,55},F},{var,{117,58},OptSt}},{var,{117,67},StMap0}}]} |
| beam_ssa_dead | 2 | 1 | Emission | unclassified form | — | Unsupported direct OTP form: {{match,{65,35},{var,{65,35},rec0},{var,{65,35},St}},{case,{65,41},{var,{65,35},rec0},[{clause,{65,41},[{tuple,{...,...},[...,...,...,...,...,...]}],[],[{call,{...,...},{...,...,...,...},[...,...,...]}]},{clause,[{generated,true},{location,{...,...}}],[{var,[...,...],_}],[],[{call,[...,...],{...,...,...,...},[...]}]}]}} |
| beam_ssa_destructive_update | 2 | 1 | Emission | atom | 127 | Unsupported direct OTP form: {atom,{127,6},skip} |
| beam_ssa_ss | 1 | 19 | Source | attribute compile | 34 | Unsupported direct OTP form: beam_ssa_ss {attribute,{34,2},compile,{inline,[{add_edge,4},{add_vertex,3}]}} |
| beam_ssa_throw | 3 | 1 | Emission | unapproved import gb_sets:singleton/1 | — | Unsupported direct OTP form: gb_sets:singleton/1 |
| beam_types | 1 | 28 | Emission | maybe | 1194 | Unsupported direct OTP form: {maybe,{1194,5},[{maybe_match,{1195,20},{tuple,{1195,9},[{atom,{...,...},ok},{var,{...,...},Name}]},{case,{1196,13},{tuple,{1196,18},[{...,...,...},{...,...,...}]},[{clause,{...,...},[...],[],[...]},{clause,{...,...},[...],[],[...]},{clause,{...,...},[...],[],[...]},{clause,{...,...},[...],[],[...]}]}},{maybe_match,{1202,13},{map |
| dialyzer_clean_core | 1 | 1 | Emission | unapproved import cerl:type/1 | — | Unsupported direct OTP form: cerl:type/1 |
| dialyzer_dep | 1 | 1 | Emission | unapproved import cerl:type/1 | — | Unsupported direct OTP form: cerl:type/1 |
| erts_code_purger | 1 | 6 | Emission | unapproved import erlang:register/2 | — | Unsupported direct OTP form: erlang:register/2 |
| erts_dirty_process_signal_handler | 1 | 1 | Emission | receive | 39 | Unsupported direct OTP form: {receive,{39,9},[{clause,{40,6},[{var,{40,6},Request}],[],[{try,{41,17},[{...,...,...,...}],[],[{...,...,...,[],...}],[]}]}]} |
| ftp_progress | 1 | 4 | Emission | unapproved import erlang:spawn_link/3 | — | Unsupported direct OTP form: erlang:spawn_link/3 |
| inets_app | 1 | 2 | Emission | unapproved import inets_sup:start_link/0 | — | Unsupported direct OTP form: inets_sup:start_link/0 |
| instrument | 1 | 4 | Emission | unapproved import erts_internal:no_aux_work_threads/0 | — | Unsupported direct OTP form: erts_internal:no_aux_work_threads/0 |
| io_lib_fread | 1 | 2 | Emission | unclassified form | — | Unsupported direct OTP form: =:= |
| json | 1 | 23 | Source | attribute dialyzer | 36 | Unsupported direct OTP form: json {attribute,{36,2},dialyzer,no_improper_lists} |
| log_mf_h | 1 | 8 | Source | attribute compile | 40 | Unsupported direct OTP form: log_mf_h {attribute,{40,2},compile,nowarn_deprecated_catch} |
| megaco_ber_encoder | 2 | 10 | Emission | unapproved import megaco_binary_encoder_lib:version_of/4 | — | Unsupported direct OTP form: megaco_binary_encoder_lib:version_of/4 |
| megaco_binary_encoder | 2 | 10 | Emission | unapproved import megaco_binary_encoder_lib:encode_message/5 | — | Unsupported direct OTP form: megaco_binary_encoder_lib:encode_message/5 |
| megaco_binary_encoder_lib | 1 | 10 | Source | attribute dialyzer | 147 | Unsupported direct OTP form: megaco_binary_encoder_lib {attribute,{147,2},dialyzer,{nowarn_function,{do_encode_transaction,5}}} |
| megaco_binary_term_id | 2 | 2 | Emission | unclassified form | — | Unsupported direct OTP form: =:= |
| megaco_binary_term_id_gen | 1 | 4 | Emission | unapproved import lists:sum/1 | — | Unsupported direct OTP form: lists:sum/1 |
| megaco_compact_text_encoder_v1 | 1 | 7 | Source | attribute dialyzer | 2308 | Unsupported direct OTP form: megaco_compact_text_encoder_v1 {attribute,{2308,2},dialyzer,{nowarn_function,{enc_list,4}}} |
| megaco_compact_text_encoder_v2 | 1 | 7 | Source | attribute dialyzer | 2693 | Unsupported direct OTP form: megaco_compact_text_encoder_v2 {attribute,{2693,2},dialyzer,{nowarn_function,{enc_list,4}}} |
| megaco_compact_text_encoder_v3 | 1 | 7 | Source | attribute dialyzer | 3364 | Unsupported direct OTP form: megaco_compact_text_encoder_v3 {attribute,{3364,2},dialyzer,{nowarn_function,{enc_list,4}}} |
| megaco_erl_dist_encoder | 2 | 11 | Source | attribute compile | 31 | Unsupported direct OTP form: megaco_erl_dist_encoder {attribute,{31,2},compile,[{nowarn_possibly_unsafe_function,{erlang,binary_to_term,1}}]} |
| megaco_erl_dist_encoder_mc | 1 | 4 | Emission | lc | 73 | Unsupported direct OTP form: {lc,{73,31},{call,{73,32},{atom,{73,32},e},[{var,{73,34},T},{var,{73,37},V}]},[{generate,{73,45},{var,{73,43},T},{var,{73,48},L}}]} |
| megaco_monitor | 1 | 34 | Emission | unclassified form | — | Unsupported direct OTP form: {{tuple,{101,6},[{atom,{101,7},ok},{call,{101,11},{remote,{101,14},{atom,{...,...},ets},{atom,{...,...},lookup_element}},[{atom,{...,...},megaco_requests},{var,{...,...},Key},{var,{...,...},Field}]}]}} |
| megaco_per_encoder | 2 | 10 | Emission | unapproved import megaco_binary_encoder_lib:version_of/4 | — | Unsupported direct OTP form: megaco_binary_encoder_lib:version_of/4 |
| megaco_per_media_gateway_control_v1 | 1 | 220 | Source | source path | — | Unexpected direct OTP source input: megaco_per_media_gateway_control_v1 |
| megaco_per_media_gateway_control_v2 | 1 | 254 | Source | source path | — | Unexpected direct OTP source input: megaco_per_media_gateway_control_v2 |
| megaco_per_media_gateway_control_v3 | 1 | 268 | Source | source path | — | Unexpected direct OTP source input: megaco_per_media_gateway_control_v3 |
| megaco_pretty_text_encoder_v1 | 1 | 7 | Source | attribute dialyzer | 2308 | Unsupported direct OTP form: megaco_pretty_text_encoder_v1 {attribute,{2308,2},dialyzer,{nowarn_function,{enc_list,4}}} |
| megaco_pretty_text_encoder_v2 | 1 | 8 | Source | attribute dialyzer | 2693 | Unsupported direct OTP form: megaco_pretty_text_encoder_v2 {attribute,{2693,2},dialyzer,{nowarn_function,{enc_list,4}}} |
| megaco_pretty_text_encoder_v3 | 1 | 7 | Source | attribute dialyzer | 3364 | Unsupported direct OTP form: megaco_pretty_text_encoder_v3 {attribute,{3364,2},dialyzer,{nowarn_function,{enc_list,4}}} |
| megaco_sdp | 1 | 3 | Source | attribute compile | 56 | Unsupported direct OTP form: megaco_sdp {attribute,{56,2},compile,{no_auto_import,[{error,1}]}} |
| megaco_text_scanner | 1 | 2 | Emission | call | 52 | Unsupported direct OTP form: {call,{52,32},{remote,{52,32},{atom,{52,32},erlang},{atom,{52,32},byte_size}},[{var,{52,42},Bin}]} |
| prim_eval | 1 | 1 | Emission | unapproved import erlang:nif_error/1 | — | Unsupported direct OTP form: erlang:nif_error/1 |
| raw_file_io_compressed | 1 | 19 | Emission | unapproved import erlang:make_ref/0 | — | Unsupported direct OTP form: erlang:make_ref/0 |
| sasl | 2 | 4 | Emission | fun | 146 | Unsupported direct OTP form: {fun,{146,38},{function,{atom,{146,42},logger_filters},{atom,{146,57},remote_gl},{integer,{146,67},2}}} |
| sys_core_prepare | 1 | 1 | Emission | unapproved import cerl_trees:next_free_variable_name/1 | — | Unsupported direct OTP form: cerl_trees:next_free_variable_name/1 |
| trace | 1 | 11 | Source | attribute compile | 145 | Unsupported direct OTP form: trace {attribute,{145,2},compile,{inline,[{error_with_inherited_info,3}]}} |
| versions | 1 | 8 | Emission | bin | 106 | Unsupported direct OTP form: {bin,{106,23},[{bin_element,{106,24},{string,{106,24},[48,46]},default,[utf8]}]} |
| xmerl | 3 | 10 | Emission | unapproved import xmerl_lib:expand_content/1 | — | Unsupported direct OTP form: xmerl_lib:expand_content/1 |
| xmerl_html | 3 | 7 | Source | attribute import | 39 | Unsupported direct OTP form: xmerl_html {attribute,{39,2},import,{xmerl_lib,[{start_tag,2},{end_tag,1},{is_empty_data,1},{find_attribute,2},{export_text,1},{export_comment,1}]}} |
| xmerl_lib | 2 | 41 | Emission | lc | 385 | Unsupported direct OTP form: {lc,{385,5},{call,{385,6},{atom,{385,6},attr_string},[{var,{385,18},A}]},[{generate,{385,26},{var,{385,24},A},{var,{385,29},Attrs}}]} |
| xmerl_otpsgml | 3 | 6 | Source | attribute import | 38 | Unsupported direct OTP form: xmerl_otpsgml {attribute,{38,2},import,{xmerl_lib,[{markup,3},{start_tag,2},{is_empty_data,1},{export_text,1}]}} |
| xmerl_sgml | 3 | 5 | Source | attribute import | 37 | Unsupported direct OTP form: xmerl_sgml {attribute,{37,2},import,{xmerl_lib,[{markup,3},{find_attribute,2},{export_text,1}]}} |
| xmerl_ucs | 1 | 31 | Source | attribute compile | 26 | Unsupported direct OTP form: xmerl_ucs {attribute,{26,2},compile,[verbose,report_warnings,warn_unused_vars]} |
| xmerl_uri | 1 | 2 | Emission | char | 59 | Unsupported direct OTP form: {char,{59,32},97} |
| xmerl_validate | 3 | 1 | Emission | try | 43 | Unsupported direct OTP form: {try,{43,5},[{call,{44,9},{atom,{44,9},do_validation},[{call,{44,23},{atom,{...,...},read_rules},[{...,...,...},{...,...,...}]},{var,{44,46},XML},{var,{44,50},Rules},{var,{44,56},S}]}],[],[{clause,{47,9},[{tuple,{47,9},[{...,...,...},{...,...,...},{...,...,...}]}],[],[{tuple,{47,36},[{...,...,...},{...,...,...}]}]},{clause,{48,9} |
| xmerl_xml | 3 | 6 | Source | attribute import | 37 | Unsupported direct OTP form: xmerl_xml {attribute,{37,2},import,{xmerl_lib,[{markup,3},{empty_tag,2},{export_text,1},{export_cdata,1},{export_comment,1}]}} |
| xmerl_xml_indent | 3 | 5 | Source | attribute import | 40 | Unsupported direct OTP form: xmerl_xml_indent {attribute,{40,2},import,{xmerl_lib,[{markup,3},{empty_tag,2},{export_text,1},{export_comment,1}]}} |
| xmerl_xpath_scan | 3 | 2 | Emission | char | 120 | Unsupported direct OTP form: {char,{120,39},48} |

## First rejection by dependency chain

A group is clear at this stage if each member and every statically required candidate emitted source. A failed dependency contributes its first known rejection to each importer. The single-reason column counts chains with one distinct known reason across all required inputs. Removing that reason can reveal later failures. Affected totals can overlap.

| First known reason | Affected modules | Affected MFAs | Single-reason MFAs | Single-reason modules |
| --- | --- | --- | --- | --- |
| Source / source path | 4 | 745 | 745 | asn1ct_rtt, megaco_per_media_gateway_control_v1, megaco_per_media_gateway_control_v2, megaco_per_media_gateway_control_v3 |
| Outside probe / registration metadata only | 10 | 81 | 81 | KEMAlgorithmInformation-2023, PKIX-CommonTypes-2009, RFC5639, pubkey_policy_tree, pubkey_translation, ssl_app, ssl_cipher_format, ssl_dh_groups, ssl_srp_primes, tls_bloom_filter |
| Source / attribute dialyzer | 12 | 130 | 76 | json, megaco_binary_encoder_lib, megaco_compact_text_encoder_v1, megaco_compact_text_encoder_v2, megaco_compact_text_encoder_v3, megaco_pretty_text_encoder_v1, megaco_pretty_text_encoder_v2, megaco_pretty_text_encoder_v3 |
| Source / attribute compile | 17 | 171 | 72 | beam_ssa_ss, log_mf_h, megaco_sdp, trace, xmerl_ucs |
| Emission / lc | 16 | 138 | 40 | beam_ssa, megaco_erl_dist_encoder_mc |
| Emission / unclassified form | 4 | 39 | 36 | io_lib_fread, megaco_monitor |
| Emission / maybe | 7 | 59 | 28 | beam_types |
| Emission / unapproved import erlang:make_ref/0 | 1 | 19 | 19 | raw_file_io_compressed |
| Emission / bin | 1 | 8 | 8 | versions |
| Input / source or callback pins | 1 | 7 | 7 | asn1ct_name |
| Emission / unapproved import erlang:register/2 | 1 | 6 | 6 | erts_code_purger |
| Emission / unapproved import lists:sum/1 | 2 | 6 | 4 | megaco_binary_term_id_gen |
| Emission / unapproved import erlang:spawn_link/3 | 1 | 4 | 4 | ftp_progress |
| Emission / unapproved import erts_internal:no_aux_work_threads/0 | 1 | 4 | 4 | instrument |
| Emission / char | 2 | 4 | 2 | xmerl_uri |
| Emission / call | 1 | 2 | 2 | megaco_text_scanner |
| Emission / unapproved import cerl:type/1 | 2 | 2 | 2 | dialyzer_clean_core, dialyzer_dep |
| Emission / unapproved import inets_sup:start_link/0 | 1 | 2 | 2 | inets_app |
| Emission / receive | 1 | 1 | 1 | erts_dirty_process_signal_handler |
| Emission / unapproved import cerl_trees:next_free_variable_name/1 | 1 | 1 | 1 | sys_core_prepare |
| Emission / unapproved import erlang:nif_error/1 | 1 | 1 | 1 | prim_eval |
| Source / attribute import | 5 | 29 | 0 | — |
| Emission / unapproved import megaco_binary_encoder_lib:version_of/4 | 2 | 20 | 0 | — |
| Emission / unapproved import megaco_binary_encoder_lib:encode_message/5 | 1 | 10 | 0 | — |
| Emission / unapproved import xmerl_lib:expand_content/1 | 1 | 10 | 0 | — |
| Emission / fun | 1 | 4 | 0 | — |
| Emission / op - | 2 | 4 | 0 | — |
| Emission / atom | 1 | 1 | 0 | — |
| Emission / mc | 1 | 1 | 0 | — |
| Emission / try | 1 | 1 | 0 | — |
| Emission / unapproved import gb_sets:singleton/1 | 1 | 1 | 0 | — |

Source emission including static candidate dependencies cleared 0 modules covering 0 public entries. The current probe has no such module.

## Outside the source probe

| Name | Boundary |
| --- | --- |
| KEMAlgorithmInformation-2023 | registration metadata only |
| PKIX-CommonTypes-2009 | registration metadata only |
| RFC5639 | registration metadata only |
| pubkey_policy_tree | registration metadata only |
| pubkey_translation | registration metadata only |
| ssl_app | registration metadata only |
| ssl_cipher_format | registration metadata only |
| ssl_dh_groups | registration metadata only |
| ssl_srp_primes | registration metadata only |
| tls_bloom_filter | registration metadata only |

## Reproduction digests

| Input | SHA-256 |
| --- | --- |
| Runtime inventory | 97D378265F260DA2D0EF03BC3B9FEE10A1DDA8FCFF3DB90A25EA9043475073C5 |
| Generator manifest | 3F7CEADC02D092D949F8ED390F1A7CDC7C4DB9C6CF6E12DD39CC11D7E70EE420 |
| summary.json | E085999BC3563B2FA13469C1BBFD2FEA17F3C8791D32F55D3BA53431777355C6 |
| modules.json | 9269FD12BD48ED53A5CBB33E206FBF75949D656A24DBE870C81ACA4AB671A32A |
| closure.json | B4FF1C69A701EA4637DEB5773B570F690722B9FFC44CBEF8B438FD0D29B22966 |
| blockers.json | 3C9D828A6105BF8308E3EE1327546A52FFABE3E0291A84D54417C5139A26D1F4 |
| probe-draft.json | E37785148B606C85F1C37C69779F75342FC8759F9001BFB419C55EFF2928A69A |
| probe-inputs.json | 69DE1B5401944F4A0553E4136C0EE30E59CE839C07728A892FA1EBA78395645D |
| probe-results.jsonl | A19C0D2586CC624E59F0749F5D8E7D4B1A4278AC6F24D97CBE9D709D01FCD472 |
