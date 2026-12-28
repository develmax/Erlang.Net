# OTP runtime inventory

Windows x64, **OTP-29.2.1** at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`, ERTS 17.1.4. [Machine report](otp-runtime-inventory.json) · [Regeneration and interpretation](../../tools/Validation/Erlang.OtpInventory/README.md).

## Coverage

The installed distribution has **36 library directories**, 35 application descriptors and 34 libraries with primary images. Its 1321 primary modules export 46011 functions including 2642 generated module_info entries. The API denominator is **43369** after excluding exactly module_info/0 and module_info/1.

| Measure | Count |
| --- | ---: |
| Complete C# ports with separate standalone acceptance | 0 |
| All modules with direct C# registrations | 223 |
| Handwritten or host registrations with partial acceptance | 90 |
| Generated C# modules selected by the measured profiles | 133 |
| Direct API entries in generated modules | 706 |
| Complete nonempty registration sets across both groups | 206 |
| BEAM-only at the public module boundary | 1098 |
| Primary modules missing both direct registration and packaged image | 0 |
| Direct registered MFA union across separate profiles | 3680 |
| Primary MFA without a direct registration | 39689 |
| Verified compatible in the readiness ledger | 180 |
| Known divergence in the readiness ledger | 24 |
| Unverified, excluding known divergences | 43165 |
| Original modules with static native dependency signals | 63 |
| Unbound native stubs under RegisterCatalog alone | 14 |
| NotImplementedException markers in managed library and runtime sources | 0 |
| NotSupportedException markers in managed library sources | 13 |
| Exhaustive functional stub count | Unknown |

The 25 libraries with direct registrations have no standalone certification in this report. The 4 modules with only generated metadata remain in the primary total. The 541 pending ledger entries and 42624 exports outside the ledger make up the unverified set.

Each generated row binds its original source and BEAM to the [translation manifest](../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json), the generated output digest, a compiled registration method and all measured startup exports. Registration and per-call verification are independent.

Every API has a verified entry in the [readiness ledger](../mfa-compatibility.json) for `binary`, `proplists`, `queue`. This records historical decisions for that registry. 119 ledger scope strings explicitly mention OTP 29.1.1. Review their applicability to the current target before relying on them. No ledger status changes or new compatibility claims follow from registration or image preparation.

## Original distribution

The primary set is exactly `lib/*/ebin/*.beam` and matches `code:all_available/0` without the temporary capture module. The .app descriptors list 1289 names. Additional primary images are asn1 (21), diameter (8), erts (3). Installed extensions and examples contribute 45 separate images and 361 extra non-metadata exports.

22 preloaded modules expose 775 API signatures. Each live module_info export set matches its stored BEAM export table. The 553 static native signatures from system_info(snifs) match bif.tab, including quoted operators. 0 are absent from the export tables. Additional is_builtin/3 signatures are `erlang:apply/2`, `erlang:apply/3`, `erlang:yield/0`.

The [source inventory](../otp-inventory.md) has 1289 declaration rows. 35 lack a primary image, including 20 documentation rows. 67 primary modules have no matching source declaration row before preprocessing. Installed .erl files match the vendor copies for 1320 modules. Modules without an installed .erl source are `ELDAPv3`. Source-only names are outside the installed export denominator.

## Application and library inventory

| Library | Version | Declared | Primary | API | Direct MFA | Partial hand ports | Generated C# | BEAM-only | Verified MFA | Known |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| asn1 | 5.5.3 | 1 | 22 | 232 | 18 | 0 | 3 | 19 | 0 | 0 |
| common_test | 1.32 | 47 | 47 | 884 | 7 | 0 | 2 | 45 | 0 | 0 |
| compiler | 10.0.10 | 59 | 59 | 521 | 429 | 3 | 13 | 43 | 0 | 0 |
| crypto | 5.11 | 2 | 2 | 106 | 0 | 0 | 0 | 2 | 0 | 0 |
| debugger | 7.0 | 24 | 24 | 248 | 3 | 0 | 1 | 23 | 0 | 0 |
| dialyzer | 6.1 | 29 | 29 | 396 | 0 | 0 | 0 | 29 | 0 | 0 |
| diameter | 2.7.3 | 39 | 47 | 904 | 29 | 0 | 9 | 38 | 0 | 0 |
| edoc | 1.5 | 21 | 21 | 168 | 0 | 0 | 0 | 21 | 0 | 0 |
| eldap | 1.4 | 2 | 2 | 158 | 0 | 0 | 0 | 2 | 0 | 0 |
| erl_interface | 5.8.3 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| erts | 17.1.4 | 19 | 22 | 775 | 566 | 10 | 0 | 12 | 83 | 13 |
| et | 1.8 | 6 | 6 | 62 | 6 | 0 | 1 | 5 | 0 | 0 |
| eunit | 2.11 | 13 | 13 | 115 | 2 | 0 | 2 | 11 | 0 | 0 |
| ftp | 1.2.6 | 6 | 6 | 99 | 5 | 0 | 2 | 4 | 0 | 0 |
| inets | 9.8.3 | 63 | 63 | 552 | 9 | 0 | 5 | 58 | 0 | 0 |
| jinterface | 1.16 | — | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| kernel | 11.0.6 | 104 | 104 | 1997 | 670 | 27 | 5 | 72 | 0 | 0 |
| megaco | 4.9.2 | 65 | 65 | 2049 | 54 | 0 | 12 | 53 | 0 | 0 |
| mnesia | 4.28 | 31 | 31 | 844 | 11 | 0 | 4 | 27 | 0 | 0 |
| observer | 2.19 | 44 | 44 | 405 | 0 | 0 | 0 | 44 | 0 | 0 |
| odbc | 2.17.3 | 3 | 3 | 35 | 3 | 0 | 2 | 1 | 0 | 0 |
| os_mon | 2.12.2 | 8 | 8 | 94 | 0 | 0 | 0 | 8 | 0 | 0 |
| parsetools | 2.8 | 4 | 4 | 22 | 0 | 0 | 0 | 4 | 0 | 0 |
| public_key | 1.21.10 | 42 | 42 | 2820 | 0 | 0 | 0 | 42 | 0 | 0 |
| reltool | 1.1 | 9 | 9 | 146 | 13 | 0 | 1 | 8 | 0 | 0 |
| runtime_tools | 2.5.1 | 13 | 13 | 210 | 17 | 1 | 3 | 9 | 0 | 0 |
| sasl | 4.4 | 17 | 17 | 168 | 12 | 0 | 1 | 16 | 0 | 0 |
| snmp | 5.20.7 | 90 | 90 | 1540 | 42 | 0 | 18 | 72 | 0 | 0 |
| ssh | 6.1.1 | 43 | 43 | 597 | 3 | 0 | 3 | 40 | 0 | 0 |
| ssl | 11.8.1 | 78 | 78 | 1091 | 67 | 0 | 21 | 57 | 0 | 0 |
| stdlib | 8.1.3 | 98 | 98 | 2507 | 1549 | 48 | 5 | 45 | 97 | 11 |
| syntax_tools | 4.1.1 | 9 | 9 | 424 | 24 | 1 | 1 | 7 | 0 | 0 |
| tftp | 1.4 | 8 | 8 | 51 | 11 | 0 | 3 | 5 | 0 | 0 |
| tools | 4.2.3 | 16 | 16 | 379 | 0 | 0 | 0 | 16 | 0 | 0 |
| wx | 2.7.1 | 241 | 241 | 22493 | 1 | 0 | 1 | 240 | 0 | 0 |
| xmerl | 2.2.1 | 35 | 35 | 277 | 129 | 0 | 15 | 20 | 0 | 0 |

## Registration paths

Each column describes a separately measured profile. The union counts each MFA once. No single deployment is inferred from that union. Default is a fresh ProcessRuntime. Ledger adds OtpModules. Selected uses explicit Managed choices in a closed startup request. Host loads public C# component registrations with missing startup dependencies still unresolved. Catalog adds the public native providers to a fresh runtime.

| Module | API | Default | Ledger | Selected | Host | Catalog additions | Union | Verified | Known |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| alarm_handler | 12 | 0 | 0 | 12 | 0 | 0 | 12 | 0 | 0 |
| application | 39 | 0 | 9 | 39 | 0 | 0 | 39 | 0 | 0 |
| application_controller | 46 | 0 | 6 | 33 | 0 | 0 | 35 | 0 | 0 |
| array | 50 | 0 | 0 | 50 | 0 | 0 | 50 | 0 | 0 |
| asn1ct_eval_ext | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| asn1ct_name | 7 | 0 | 0 | 7 | 0 | 0 | 7 | 0 | 0 |
| asn1ct_table | 9 | 0 | 0 | 9 | 0 | 0 | 9 | 0 | 0 |
| base64 | 13 | 0 | 0 | 13 | 0 | 0 | 13 | 0 | 0 |
| beam_bounds | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| beam_call_types | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| beam_dict | 24 | 0 | 0 | 24 | 0 | 0 | 24 | 0 | 0 |
| beam_flatten | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| beam_opcodes | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| beam_ssa | 36 | 0 | 0 | 36 | 0 | 0 | 36 | 0 | 0 |
| beam_ssa_ss | 19 | 0 | 0 | 19 | 0 | 0 | 19 | 0 | 0 |
| beam_types | 28 | 0 | 0 | 28 | 0 | 0 | 28 | 0 | 0 |
| beam_utils | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| binary | 31 | 31 | 31 | 31 | 0 | 0 | 31 | 31 | 0 |
| calendar | 36 | 0 | 0 | 36 | 0 | 0 | 36 | 0 | 0 |
| cerl | 267 | 0 | 0 | 267 | 0 | 0 | 267 | 0 | 0 |
| cerl_clauses | 7 | 0 | 0 | 7 | 0 | 0 | 7 | 0 | 0 |
| cerl_trees | 12 | 0 | 0 | 12 | 0 | 0 | 12 | 0 | 0 |
| code | 69 | 0 | 0 | 0 | 69 | 0 | 69 | 0 | 0 |
| core_lib | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| ct_master_status | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| ct_suite | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| dbg_idb | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| dets | 64 | 0 | 0 | 0 | 64 | 0 | 64 | 0 | 0 |
| dets_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| diameter_config_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| diameter_etcp_sup | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| diameter_misc_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| diameter_peer_fsm_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| diameter_sctp_sup | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| diameter_service_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| diameter_tcp_sup | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| diameter_transport_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| diameter_watchdog_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| dict | 21 | 0 | 0 | 21 | 0 | 0 | 21 | 0 | 0 |
| digraph | 34 | 0 | 0 | 34 | 0 | 0 | 34 | 0 | 0 |
| digraph_utils | 18 | 0 | 0 | 18 | 0 | 0 | 18 | 0 | 0 |
| disk_log | 48 | 0 | 0 | 48 | 0 | 0 | 48 | 0 | 0 |
| disk_log_1 | 44 | 0 | 0 | 44 | 0 | 0 | 44 | 0 | 0 |
| disk_log_server | 12 | 0 | 0 | 12 | 0 | 0 | 12 | 0 | 0 |
| disk_log_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| dtls_connection_sup | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| dtls_listener_sup | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| dtls_server_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| dtls_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| epp | 24 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| erl_anno | 19 | 0 | 0 | 19 | 0 | 0 | 19 | 0 | 0 |
| erl_bifs | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| erl_bits | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| erl_comment_scan | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| erl_ddll | 18 | 0 | 0 | 0 | 0 | 1 | 1 | 0 | 0 |
| erl_features | 15 | 0 | 0 | 14 | 0 | 0 | 14 | 0 | 0 |
| erl_internal | 14 | 0 | 0 | 14 | 0 | 0 | 14 | 0 | 0 |
| erl_posix_msg | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| erl_prim_loader | 20 | 0 | 0 | 20 | 0 | 0 | 20 | 0 | 0 |
| erl_scan | 16 | 0 | 0 | 11 | 0 | 0 | 11 | 0 | 0 |
| erl_tar | 14 | 0 | 0 | 14 | 0 | 0 | 14 | 0 | 0 |
| erl_tracer | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| erlang | 351 | 351 | 351 | 351 | 0 | 0 | 351 | 83 | 13 |
| erpc | 33 | 0 | 3 | 33 | 0 | 0 | 33 | 0 | 0 |
| error_logger | 29 | 0 | 2 | 29 | 0 | 0 | 29 | 0 | 0 |
| erts_debug | 33 | 0 | 0 | 0 | 0 | 12 | 12 | 0 | 0 |
| erts_internal | 99 | 8 | 8 | 99 | 0 | 42 | 99 | 0 | 0 |
| et | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| ets | 76 | 0 | 0 | 76 | 0 | 51 | 76 | 0 | 0 |
| eunit_autoexport | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| eunit_striptests | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| file | 69 | 0 | 0 | 69 | 0 | 0 | 69 | 0 | 0 |
| file_io_server | 4 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| filelib | 24 | 0 | 0 | 24 | 0 | 0 | 24 | 0 | 0 |
| filename | 19 | 0 | 0 | 19 | 0 | 0 | 19 | 0 | 0 |
| ftp_app | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| ftp_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| gb_sets | 42 | 0 | 0 | 42 | 0 | 0 | 42 | 0 | 0 |
| gb_trees | 31 | 0 | 0 | 31 | 0 | 0 | 31 | 0 | 0 |
| gen | 30 | 0 | 0 | 30 | 0 | 0 | 30 | 0 | 0 |
| gen_event | 44 | 0 | 0 | 44 | 0 | 0 | 44 | 0 | 0 |
| gen_server | 42 | 0 | 10 | 42 | 0 | 0 | 42 | 0 | 0 |
| gen_statem | 40 | 0 | 0 | 40 | 0 | 0 | 40 | 0 | 0 |
| graph | 63 | 0 | 0 | 63 | 0 | 0 | 63 | 0 | 0 |
| httpc_handler_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| httpc_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| httpd_custom_api | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| inets_service | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| inets_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| init | 23 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| io | 53 | 1 | 1 | 3 | 53 | 0 | 53 | 0 | 0 |
| io_lib | 68 | 0 | 0 | 31 | 0 | 0 | 31 | 0 | 0 |
| io_lib_format | 12 | 0 | 0 | 8 | 0 | 0 | 8 | 0 | 0 |
| io_lib_fread | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| kernel | 4 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| kernel_refc | 8 | 0 | 0 | 8 | 0 | 0 | 8 | 0 | 0 |
| lists | 91 | 91 | 91 | 91 | 0 | 0 | 91 | 0 | 0 |
| logger | 77 | 0 | 26 | 77 | 0 | 0 | 77 | 0 | 0 |
| logger_config | 14 | 0 | 0 | 14 | 0 | 0 | 14 | 0 | 0 |
| logger_filters | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| logger_handler | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| logger_handler_watcher | 7 | 0 | 0 | 7 | 0 | 0 | 7 | 0 | 0 |
| maps | 34 | 34 | 34 | 34 | 0 | 0 | 34 | 0 | 0 |
| math | 26 | 26 | 26 | 26 | 0 | 0 | 26 | 0 | 0 |
| megaco_config_misc | 11 | 0 | 0 | 11 | 0 | 0 | 11 | 0 | 0 |
| megaco_edist_compress | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| megaco_encoder | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| megaco_misc_sup | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| megaco_stats | 10 | 0 | 0 | 10 | 0 | 0 | 10 | 0 | 0 |
| megaco_sup | 7 | 0 | 0 | 7 | 0 | 0 | 7 | 0 | 0 |
| megaco_tcp_accept_sup | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| megaco_tcp_sup | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| megaco_timer | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| megaco_trans_sup | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| megaco_transport | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| megaco_user | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| mnesia_backend_type | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| mnesia_checkpoint_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| mnesia_ext_sup | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| mnesia_kernel_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| net_kernel | 45 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| odbc_app | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| odbc_sup | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| orddict | 21 | 0 | 0 | 21 | 0 | 0 | 21 | 0 | 0 |
| ordsets | 21 | 21 | 21 | 21 | 0 | 0 | 21 | 6 | 0 |
| os | 20 | 0 | 0 | 20 | 0 | 0 | 20 | 0 | 0 |
| otp_internal | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| persistent_term | 7 | 0 | 0 | 7 | 0 | 7 | 7 | 0 | 0 |
| prettypr | 20 | 0 | 0 | 20 | 0 | 0 | 20 | 0 | 0 |
| prim_buffer | 11 | 0 | 0 | 10 | 0 | 0 | 10 | 0 | 0 |
| prim_file | 51 | 0 | 0 | 36 | 0 | 0 | 36 | 0 | 0 |
| prim_zip | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| proc_lib | 39 | 0 | 39 | 39 | 0 | 0 | 39 | 0 | 11 |
| proplists | 22 | 22 | 22 | 22 | 0 | 0 | 22 | 22 | 0 |
| queue | 38 | 38 | 38 | 38 | 0 | 0 | 38 | 38 | 0 |
| ram_file | 18 | 0 | 0 | 18 | 0 | 0 | 18 | 0 | 0 |
| rand | 41 | 0 | 0 | 41 | 0 | 0 | 41 | 0 | 0 |
| random | 8 | 0 | 0 | 8 | 0 | 0 | 8 | 0 | 0 |
| raw_file_io | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| raw_file_io_compressed | 19 | 0 | 0 | 19 | 0 | 0 | 19 | 0 | 0 |
| raw_file_io_deflate | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| raw_file_io_delayed | 24 | 0 | 0 | 24 | 0 | 0 | 24 | 0 | 0 |
| raw_file_io_inflate | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| raw_file_io_list | 19 | 0 | 0 | 17 | 0 | 0 | 17 | 0 | 0 |
| re | 15 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| rec_env | 16 | 0 | 0 | 16 | 0 | 0 | 16 | 0 | 0 |
| records | 8 | 8 | 8 | 8 | 0 | 0 | 8 | 0 | 0 |
| reltool_fgraph | 13 | 0 | 0 | 13 | 0 | 0 | 13 | 0 | 0 |
| rpc | 35 | 0 | 2 | 35 | 0 | 0 | 35 | 0 | 0 |
| runtime_tools | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| runtime_tools_sup | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| scheduler | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| seq_trace | 9 | 0 | 0 | 9 | 0 | 0 | 9 | 0 | 0 |
| sets | 23 | 0 | 0 | 23 | 0 | 0 | 23 | 0 | 0 |
| snmpa_authentication_service | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpa_discovery_handler_default | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpa_error | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| snmpa_error_report | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpa_get_mechanism | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpa_mib_data | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpa_mib_storage | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpa_misc_sup | 8 | 0 | 0 | 8 | 0 | 0 | 8 | 0 | 0 |
| snmpa_net_if_filter | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| snmpa_network_interface | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpa_notification_filter | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpa_set_mechanism | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpm_misc_sup | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| snmpm_net_if_filter | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| snmpm_network_interface | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpm_user | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| snmpm_user_default | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| snmpm_user_old | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| sofs | 83 | 0 | 0 | 83 | 0 | 0 | 83 | 0 | 0 |
| ssh_client_key_api | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| ssh_server_key_api | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| ssh_sftpd_file_api | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| ssl_admin_sup | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| ssl_client_session_cache_db | 8 | 0 | 0 | 8 | 0 | 0 | 8 | 0 | 0 |
| ssl_connection_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| ssl_crl_cache_api | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| ssl_dist_admin_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| ssl_dist_connection_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| ssl_listen_tracker_sup | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| ssl_server_session_cache_db | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| ssl_session_cache_api | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| ssl_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| string | 71 | 1 | 1 | 71 | 0 | 0 | 71 | 0 | 0 |
| supervisor | 24 | 0 | 14 | 24 | 0 | 0 | 24 | 0 | 0 |
| sys | 37 | 0 | 2 | 37 | 0 | 0 | 37 | 0 | 0 |
| sys_core_fold_lists | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| tftp_app | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| tftp_logger | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| tftp_sup | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| timer | 36 | 0 | 0 | 36 | 0 | 0 | 36 | 0 | 0 |
| tls_connection_sup | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| tls_dist_server_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| tls_dist_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| tls_dyn_connection_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| tls_server_session_ticket_sup | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| tls_server_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| tls_sup | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| unicode | 22 | 0 | 0 | 22 | 0 | 0 | 22 | 0 | 0 |
| unicode_util | 20 | 0 | 0 | 20 | 0 | 0 | 20 | 0 | 0 |
| versions | 8 | 0 | 0 | 8 | 0 | 0 | 8 | 0 | 0 |
| wrap_log_reader | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| wxDataObject | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| xmerl | 10 | 0 | 0 | 10 | 0 | 0 | 10 | 0 | 0 |
| xmerl_b64Bin_scan | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| xmerl_html | 7 | 0 | 0 | 7 | 0 | 0 | 7 | 0 | 0 |
| xmerl_lib | 41 | 0 | 0 | 41 | 0 | 0 | 41 | 0 | 0 |
| xmerl_otpsgml | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| xmerl_sax_old_dom | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| xmerl_sax_simple_dom | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| xmerl_sgml | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| xmerl_text | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| xmerl_ucs | 31 | 0 | 0 | 31 | 0 | 0 | 31 | 0 | 0 |
| xmerl_uri | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| xmerl_validate | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| xmerl_xml | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| xmerl_xml_indent | 5 | 0 | 0 | 5 | 0 | 0 | 5 | 0 | 0 |
| xmerl_xpath_scan | 2 | 0 | 0 | 2 | 0 | 0 | 2 | 0 | 0 |
| zip | 22 | 0 | 0 | 22 | 0 | 0 | 22 | 0 | 0 |
| zlib | 29 | 0 | 0 | 28 | 0 | 0 | 28 | 0 | 0 |

Across separate startup profiles the public API selected 219 distinct modules out of 221 recognized module names. Each profile selects one provider per module. The totals combine their distinct exports. A single VM may expose fewer functions.

| Profile | Local file server | Selected modules | Managed-only modules | Excluded choices |
| --- | --- | ---: | ---: | ---: |
| `ordinary` | False | 206 | 206 | 9 |
| `local-file-scan` | True | 28 | 28 | 0 |
| `archive-text` | True | 50 | 50 | 0 |
| `disk-service` | True | 54 | 54 | 0 |
| `kernel-safe` | True | 56 | 56 | 0 |
| `language-writer` | True | 55 | 55 | 0 |

Strict Managed-only startup selected 219 distinct modules. Each profile matched its ordinary launch in exports, dependencies, assemblies and native delegates. Invocation requires separate tests.
The runtime assembly contains 2 BEAM resources. The registry scan checks source ownership. Embedded helper use and callback dispatch need execution tests.

- In `ordinary` the `code` choice needs `beam_lib`, `code_server`, `erl_features`, `io`, `io_lib`.
- In `ordinary` the `dets` choice needs `dets_server`, `io`, `io_lib`, `qlc`.
- In `ordinary` the `disk_log_1` choice needs `io`.
- In `ordinary` the `erl_features` choice needs `io_lib`.
- In `ordinary` the `erl_scan` choice needs `erl_features`.
- In `ordinary` the `erl_tar` choice needs `io`.
- In `ordinary` the `io` choice needs `erl_parse`, `erl_scan`, `io_lib`.
- In `ordinary` the `wrap_log_reader` choice needs `disk_log`, `disk_log_1`.
- In `ordinary` the `zip` choice needs `io`.

## Original backend admission

1321 packaged primary images match the installed bytes and catalog digests. Preparation with RegisterCatalog and no separate driver or regex provider passed 1319 of 1321. The prepared images captured 541 primitive bindings. 36 bindings have no public C# registration in the measured union. All prepared images were disposed without publication or on_load. See [configured catalog validation](../../tools/Validation/Erlang.OtpCatalogValidation/README.md) for the additional providers.

- `erl_ddll` refused for `erl_ddll:demonitor/1`, `erl_ddll:info/2`, `erl_ddll:loaded_drivers/0`, `erl_ddll:monitor/2`, `erl_ddll:try_load/3`, `erl_ddll:try_unload/2`.
- `re` refused for `re:compile/1`, `re:compile/2`, `re:import/1`, `re:inspect/2`, `re:internal_run/4`, `re:run/2`, `re:run/3`, `re:version/0`.

## Dependencies

The original import tables contain 60727 edges, with 2 distinct imported signatures absent from the reference export tables. The machine report orders 1111 modules with registration gaps into 835 dependency groups. The following ranking measures the number of distinct original callers importing at least one unregistered signature. It omits dynamic calls and can include dormant paths.

| Missing dependency | Callers | Missing direct MFA | Prerequisite modules | Group |
| --- | ---: | ---: | ---: | ---: |
| wxe_util | 238 | 33 | 2 | 1 |
| wxWindow | 105 | 201 | 2 | 2 |
| wxEvtHandler | 88 | 7 | 1 | 1 |
| inet | 77 | 99 | 12 | 240 |
| erl_parse | 61 | 24 | 2 | 240 |
| erl_scan | 58 | 5 | 0 | 3 |
| wxEvent | 58 | 10 | 1 | 1 |
| wx | 52 | 23 | 2 | 1 |
| snmp_misc | 45 | 46 | 4 | 241 |
| wxControl | 43 | 184 | 3 | 4 |
| snmp_verbosity | 41 | 5 | 1 | 242 |
| crypto | 40 | 103 | 1 | 5 |
| re | 38 | 13 | 0 | 6 |
| httpd_util | 36 | 37 | 7 | 252 |
| wxSizer | 36 | 50 | 2 | 7 |
| dbg | 34 | 69 | 7 | 243 |
