# Module changes since Part 2747

All 190 modules with a C# registration in the [runtime inventory](../../remaining-work/OTP_RUNTIME_INVENTORY.md). The comparison uses the 43,369 non-metadata exports of the same 1,321 primary Windows x64 images. Each entry is a distinct function and arity. “Strict” marks inclusion in the explicit managed startup request. The [receipt](inventory.json) records the actual assemblies. A complete export list, a successful startup and a differential comparison are separate results.

The 136 newly registered modules add 1,067 functions. Of these, 113 generated modules add 447 functions and the other 23 modules add 620. The 54 existing modules retain 2,053 registrations. No module lost coverage. Of 178 complete export lists, 127 are new. The remaining 12 modules with some registrations have incomplete export lists. The other 1,131 modules still require their original images at the module boundary.

| Module | OTP application | C# source | Previous | Current | Added | Exports | Missing | Strict |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| `cerl` | compiler | Managed or host | 0 | 267 | 267 | 267 | 0 | yes |
| `sofs` | stdlib | Managed or host | 0 | 83 | 83 | 83 | 0 | yes |
| `graph` | stdlib | Generated | 0 | 63 | 63 | 63 | 0 | yes |
| `rand` | stdlib | Managed or host | 0 | 41 | 41 | 41 | 0 | yes |
| `zlib` | erts | Managed or host | 0 | 28 | 28 | 29 | 1 | yes |
| `filelib` | stdlib | Managed or host | 0 | 24 | 24 | 24 | 0 | yes |
| `raw_file_io_delayed` | kernel | Managed or host | 0 | 24 | 24 | 24 | 0 | yes |
| `os` | kernel | Managed or host | 0 | 20 | 20 | 20 | 0 | yes |
| `prettypr` | syntax_tools | Generated | 0 | 20 | 20 | 20 | 0 | yes |
| `filename` | stdlib | Managed or host | 0 | 19 | 19 | 19 | 0 | yes |
| `raw_file_io_compressed` | kernel | Managed or host | 0 | 19 | 19 | 19 | 0 | yes |
| `ram_file` | kernel | Managed or host | 0 | 18 | 18 | 18 | 0 | yes |
| `raw_file_io_list` | kernel | Managed or host | 0 | 17 | 17 | 19 | 2 | yes |
| `logger_config` | kernel | Generated | 0 | 14 | 14 | 14 | 0 | yes |
| `reltool_fgraph` | reltool | Generated | 0 | 13 | 13 | 13 | 0 | yes |
| `alarm_handler` | sasl | Generated | 0 | 12 | 12 | 12 | 0 | yes |
| `cerl_trees` | compiler | Managed or host | 0 | 12 | 12 | 12 | 0 | yes |
| `megaco_config_misc` | megaco | Generated | 0 | 11 | 11 | 11 | 0 | yes |
| `megaco_stats` | megaco | Generated | 0 | 10 | 10 | 10 | 0 | yes |
| `prim_buffer` | erts | Managed or host | 0 | 10 | 10 | 11 | 1 | yes |
| `asn1ct_table` | asn1 | Generated | 0 | 9 | 9 | 9 | 0 | yes |
| `prim_file` | erts | Managed or host | 0 | 8 | 8 | 51 | 43 | yes |
| `random` | stdlib | Generated | 0 | 8 | 8 | 8 | 0 | yes |
| `snmpa_misc_sup` | snmp | Generated | 0 | 8 | 8 | 8 | 0 | yes |
| `ssl_client_session_cache_db` | ssl | Generated | 0 | 8 | 8 | 8 | 0 | yes |
| `cerl_clauses` | compiler | Managed or host | 0 | 7 | 7 | 7 | 0 | yes |
| `logger_handler_watcher` | kernel | Generated | 0 | 7 | 7 | 7 | 0 | yes |
| `megaco_sup` | megaco | Generated | 0 | 7 | 7 | 7 | 0 | yes |
| `ct_master_status` | common_test | Generated | 0 | 6 | 6 | 6 | 0 | yes |
| `et` | et | Generated | 0 | 6 | 6 | 6 | 0 | yes |
| `megaco_tcp_sup` | megaco | Generated | 0 | 6 | 6 | 6 | 0 | yes |
| `raw_file_io_inflate` | kernel | Managed or host | 0 | 6 | 6 | 6 | 0 | yes |
| `snmpm_misc_sup` | snmp | Generated | 0 | 6 | 6 | 6 | 0 | yes |
| `snmpm_user_default` | snmp | Generated | 0 | 6 | 6 | 6 | 0 | yes |
| `ssl_server_session_cache_db` | ssl | Generated | 0 | 6 | 6 | 6 | 0 | yes |
| `tls_server_session_ticket_sup` | ssl | Generated | 0 | 6 | 6 | 6 | 0 | yes |
| `xmerl_text` | xmerl | Generated | 0 | 6 | 6 | 6 | 0 | yes |
| `beam_bounds` | compiler | Generated | 0 | 5 | 5 | 5 | 0 | yes |
| `dtls_connection_sup` | ssl | Generated | 0 | 5 | 5 | 5 | 0 | yes |
| `dtls_listener_sup` | ssl | Generated | 0 | 5 | 5 | 5 | 0 | yes |
| `megaco_misc_sup` | megaco | Generated | 0 | 5 | 5 | 5 | 0 | yes |
| `mnesia_ext_sup` | mnesia | Generated | 0 | 5 | 5 | 5 | 0 | yes |
| `raw_file_io_deflate` | kernel | Managed or host | 0 | 5 | 5 | 5 | 0 | yes |
| `ssl_listen_tracker_sup` | ssl | Generated | 0 | 5 | 5 | 5 | 0 | yes |
| `tftp_sup` | tftp | Generated | 0 | 5 | 5 | 5 | 0 | yes |
| `tls_connection_sup` | ssl | Generated | 0 | 5 | 5 | 5 | 0 | yes |
| `diameter_etcp_sup` | diameter | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `diameter_sctp_sup` | diameter | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `diameter_tcp_sup` | diameter | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `erl_bits` | stdlib | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `logger_filters` | kernel | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `megaco_tcp_accept_sup` | megaco | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `megaco_trans_sup` | megaco | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `snmpa_net_if_filter` | snmp | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `snmpm_net_if_filter` | snmp | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `tftp_logger` | tftp | Generated | 0 | 4 | 4 | 4 | 0 | yes |
| `beam_opcodes` | compiler | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `dbg_idb` | debugger | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `diameter_config_sup` | diameter | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `diameter_peer_fsm_sup` | diameter | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `diameter_service_sup` | diameter | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `diameter_transport_sup` | diameter | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `diameter_watchdog_sup` | diameter | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `erl_bifs` | compiler | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `erl_prim_loader` | erts | Managed or host | 0 | 3 | 3 | 20 | 17 | yes |
| `file_io_server` | kernel | Managed or host | 0 | 3 | 3 | 4 | 1 | yes |
| `ftp_sup` | ftp | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `httpc_handler_sup` | inets | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `megaco_timer` | megaco | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `mnesia_kernel_sup` | mnesia | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `ssl_admin_sup` | ssl | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `xmerl_sax_old_dom` | xmerl | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `xmerl_sax_simple_dom` | xmerl | Generated | 0 | 3 | 3 | 3 | 0 | yes |
| `asn1ct_eval_ext` | asn1 | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `beam_utils` | compiler | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `core_lib` | compiler | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `dets_sup` | stdlib | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `diameter_misc_sup` | diameter | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `disk_log_sup` | kernel | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `dtls_server_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `dtls_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `ftp_app` | ftp | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `httpc_sup` | inets | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `inets_sup` | inets | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `mnesia_checkpoint_sup` | mnesia | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `net_kernel` | kernel | Managed or host | 0 | 2 | 2 | 45 | 43 | yes |
| `odbc_app` | odbc | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `re` | stdlib | Managed or host | 0 | 2 | 2 | 15 | 13 | yes |
| `runtime_tools` | runtime_tools | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `snmpa_error` | snmp | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `ssl_connection_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `ssl_dist_admin_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `ssl_dist_connection_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `ssl_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `tftp_app` | tftp | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `tls_dist_server_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `tls_dist_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `tls_dyn_connection_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `tls_server_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `tls_sup` | ssl | Generated | 0 | 2 | 2 | 2 | 0 | yes |
| `beam_flatten` | compiler | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `ct_suite` | common_test | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `eunit_autoexport` | eunit | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `eunit_striptests` | eunit | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `httpd_custom_api` | inets | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `inets_service` | inets | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `init` | erts | Managed or host | 0 | 1 | 1 | 23 | 22 | yes |
| `logger_handler` | kernel | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `megaco_edist_compress` | megaco | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `megaco_encoder` | megaco | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `megaco_transport` | megaco | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `megaco_user` | megaco | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `mnesia_backend_type` | mnesia | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `odbc_sup` | odbc | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `raw_file_io` | kernel | Managed or host | 0 | 1 | 1 | 1 | 0 | yes |
| `runtime_tools_sup` | runtime_tools | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_authentication_service` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_discovery_handler_default` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_error_report` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_get_mechanism` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_mib_data` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_mib_storage` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_network_interface` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_notification_filter` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpa_set_mechanism` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpm_network_interface` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpm_user` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `snmpm_user_old` | snmp | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `ssh_client_key_api` | ssh | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `ssh_server_key_api` | ssh | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `ssh_sftpd_file_api` | ssh | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `ssl_crl_cache_api` | ssl | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `ssl_session_cache_api` | ssl | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `sys_core_fold_lists` | compiler | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `wxDataObject` | wx | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `xmerl_b64Bin_scan` | xmerl | Generated | 0 | 1 | 1 | 1 | 0 | yes |
| `application` | kernel | Managed or host | 39 | 39 | 0 | 39 | 0 | yes |
| `application_controller` | kernel | Managed or host | 6 | 6 | 0 | 46 | 40 | no |
| `array` | stdlib | Managed or host | 50 | 50 | 0 | 50 | 0 | yes |
| `base64` | stdlib | Managed or host | 13 | 13 | 0 | 13 | 0 | yes |
| `binary` | stdlib | Managed or host | 31 | 31 | 0 | 31 | 0 | yes |
| `calendar` | stdlib | Managed or host | 36 | 36 | 0 | 36 | 0 | yes |
| `code` | kernel | Managed or host | 69 | 69 | 0 | 69 | 0 | no |
| `dets` | stdlib | Managed or host | 64 | 64 | 0 | 64 | 0 | no |
| `dict` | stdlib | Managed or host | 21 | 21 | 0 | 21 | 0 | yes |
| `digraph` | stdlib | Managed or host | 34 | 34 | 0 | 34 | 0 | yes |
| `digraph_utils` | stdlib | Managed or host | 18 | 18 | 0 | 18 | 0 | yes |
| `erl_anno` | stdlib | Managed or host | 19 | 19 | 0 | 19 | 0 | yes |
| `erl_comment_scan` | syntax_tools | Managed or host | 4 | 4 | 0 | 4 | 0 | yes |
| `erl_ddll` | kernel | Managed or host | 1 | 1 | 0 | 18 | 17 | no |
| `erl_internal` | stdlib | Managed or host | 14 | 14 | 0 | 14 | 0 | yes |
| `erl_posix_msg` | stdlib | Managed or host | 1 | 1 | 0 | 1 | 0 | yes |
| `erl_tracer` | erts | Managed or host | 4 | 4 | 0 | 4 | 0 | yes |
| `erlang` | erts | Managed or host | 351 | 351 | 0 | 351 | 0 | yes |
| `erpc` | kernel | Managed or host | 33 | 33 | 0 | 33 | 0 | yes |
| `error_logger` | kernel | Managed or host | 29 | 29 | 0 | 29 | 0 | yes |
| `erts_debug` | kernel | Managed or host | 12 | 12 | 0 | 33 | 21 | no |
| `erts_internal` | erts | Managed or host | 99 | 99 | 0 | 99 | 0 | yes |
| `ets` | stdlib | Managed or host | 76 | 76 | 0 | 76 | 0 | yes |
| `file` | kernel | Managed or host | 69 | 69 | 0 | 69 | 0 | yes |
| `gb_sets` | stdlib | Managed or host | 42 | 42 | 0 | 42 | 0 | yes |
| `gb_trees` | stdlib | Managed or host | 31 | 31 | 0 | 31 | 0 | yes |
| `gen` | stdlib | Managed or host | 30 | 30 | 0 | 30 | 0 | yes |
| `gen_event` | stdlib | Managed or host | 44 | 44 | 0 | 44 | 0 | yes |
| `gen_server` | stdlib | Managed or host | 42 | 42 | 0 | 42 | 0 | yes |
| `gen_statem` | stdlib | Managed or host | 40 | 40 | 0 | 40 | 0 | yes |
| `io` | stdlib | Managed or host | 53 | 53 | 0 | 53 | 0 | no |
| `kernel_refc` | kernel | Managed or host | 8 | 8 | 0 | 8 | 0 | yes |
| `lists` | stdlib | Managed or host | 91 | 91 | 0 | 91 | 0 | yes |
| `logger` | kernel | Managed or host | 77 | 77 | 0 | 77 | 0 | yes |
| `maps` | stdlib | Managed or host | 34 | 34 | 0 | 34 | 0 | yes |
| `math` | stdlib | Managed or host | 26 | 26 | 0 | 26 | 0 | yes |
| `orddict` | stdlib | Managed or host | 21 | 21 | 0 | 21 | 0 | yes |
| `ordsets` | stdlib | Managed or host | 21 | 21 | 0 | 21 | 0 | yes |
| `otp_internal` | stdlib | Managed or host | 3 | 3 | 0 | 3 | 0 | yes |
| `persistent_term` | erts | Managed or host | 7 | 7 | 0 | 7 | 0 | yes |
| `proc_lib` | stdlib | Managed or host | 39 | 39 | 0 | 39 | 0 | yes |
| `proplists` | stdlib | Managed or host | 22 | 22 | 0 | 22 | 0 | yes |
| `queue` | stdlib | Managed or host | 38 | 38 | 0 | 38 | 0 | yes |
| `records` | stdlib | Managed or host | 8 | 8 | 0 | 8 | 0 | yes |
| `rpc` | kernel | Managed or host | 35 | 35 | 0 | 35 | 0 | yes |
| `scheduler` | runtime_tools | Managed or host | 6 | 6 | 0 | 6 | 0 | yes |
| `seq_trace` | kernel | Managed or host | 9 | 9 | 0 | 9 | 0 | yes |
| `sets` | stdlib | Managed or host | 23 | 23 | 0 | 23 | 0 | yes |
| `string` | stdlib | Managed or host | 71 | 71 | 0 | 71 | 0 | yes |
| `supervisor` | stdlib | Managed or host | 24 | 24 | 0 | 24 | 0 | yes |
| `sys` | stdlib | Managed or host | 37 | 37 | 0 | 37 | 0 | yes |
| `timer` | stdlib | Managed or host | 36 | 36 | 0 | 36 | 0 | yes |
| `unicode` | stdlib | Managed or host | 22 | 22 | 0 | 22 | 0 | yes |
| `unicode_util` | stdlib | Managed or host | 20 | 20 | 0 | 20 | 0 | yes |
