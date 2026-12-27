# OTP runtime inventory

Windows x64, **OTP-29.2.1** at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`, ERTS 17.1.4. [Machine report](otp-runtime-inventory.json) · [Regeneration and interpretation](../../tools/Validation/Erlang.OtpInventory/README.md).

## Coverage

The installed distribution has **36 library directories**, 35 application descriptors and 34 libraries with primary images. Its 1321 primary modules export 46011 functions including 2642 generated module_info entries. The API denominator is **43369** after excluding exactly module_info/0 and module_info/1.

| Measure | Count |
| --- | ---: |
| Complete C# ports with separate standalone acceptance | 0 |
| Partially managed modules with direct C# registrations | 54 |
| Complete nonempty registration sets within those modules | 51 |
| Generated C# modules selected by the measured profiles | 0 |
| BEAM-only at the public module boundary | 1267 |
| Primary modules missing both direct registration and packaged image | 0 |
| Direct registered MFA union across separate profiles | 2053 |
| Primary MFA without a direct registration | 41316 |
| Verified compatible in the readiness ledger | 180 |
| Known divergence in the readiness ledger | 24 |
| Unverified, excluding known divergences | 43165 |
| Original modules with static native dependency signals | 63 |
| Unbound native stubs under RegisterCatalog alone | 14 |
| NotImplementedException markers in managed library and runtime sources | 0 |
| NotSupportedException markers in managed library sources | 6 |
| Exhaustive functional stub count | Unknown |

The 5 libraries with direct registrations have no standalone certification in this report. The 4 modules with only generated metadata remain in the primary total. The 541 pending ledger entries and 42624 exports outside the ledger make up the unverified set.

Every API has a verified entry in the [readiness ledger](../mfa-compatibility.json) for `binary`, `proplists`, `queue`. This records historical decisions for that registry. 119 ledger scope strings explicitly mention OTP 29.1.1. Review their applicability to the current target before relying on them. No ledger status changes or new compatibility claims follow from registration or image preparation.

## Original distribution

The primary set is exactly `lib/*/ebin/*.beam` and matches `code:all_available/0` without the temporary capture module. The .app descriptors list 1289 names. Additional primary images are asn1 (21), diameter (8), erts (3). Installed extensions and examples contribute 45 separate images and 361 extra non-metadata exports.

22 preloaded modules expose 775 API signatures. Each live module_info export set matches its stored BEAM export table. The 553 static native signatures from system_info(snifs) match bif.tab, including quoted operators. 0 are absent from the export tables. Additional is_builtin/3 signatures are `erlang:apply/2`, `erlang:apply/3`, `erlang:yield/0`.

The [source inventory](../otp-inventory.md) has 1289 declaration rows. 35 lack a primary image, including 20 documentation rows. 67 primary modules have no matching source declaration row before preprocessing. Installed .erl files match the vendor copies for 1320 modules. Modules without an installed .erl source are `ELDAPv3`. Source-only names are outside the installed export denominator.

## Application and library inventory

| Library | Version | Declared | Primary | API | Direct MFA | Partial C# modules | BEAM-only | Verified MFA | Known |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| asn1 | 5.5.3 | 1 | 22 | 232 | 0 | 0 | 22 | 0 | 0 |
| common_test | 1.32 | 47 | 47 | 884 | 0 | 0 | 47 | 0 | 0 |
| compiler | 10.0.10 | 59 | 59 | 521 | 0 | 0 | 59 | 0 | 0 |
| crypto | 5.11 | 2 | 2 | 106 | 0 | 0 | 2 | 0 | 0 |
| debugger | 7.0 | 24 | 24 | 248 | 0 | 0 | 24 | 0 | 0 |
| dialyzer | 6.1 | 29 | 29 | 396 | 0 | 0 | 29 | 0 | 0 |
| diameter | 2.7.3 | 39 | 47 | 904 | 0 | 0 | 47 | 0 | 0 |
| edoc | 1.5 | 21 | 21 | 168 | 0 | 0 | 21 | 0 | 0 |
| eldap | 1.4 | 2 | 2 | 158 | 0 | 0 | 2 | 0 | 0 |
| erl_interface | 5.8.3 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| erts | 17.1.4 | 19 | 22 | 775 | 461 | 4 | 18 | 83 | 13 |
| et | 1.8 | 6 | 6 | 62 | 0 | 0 | 6 | 0 | 0 |
| eunit | 2.11 | 13 | 13 | 115 | 0 | 0 | 13 | 0 | 0 |
| ftp | 1.2.6 | 6 | 6 | 99 | 0 | 0 | 6 | 0 | 0 |
| inets | 9.8.3 | 63 | 63 | 552 | 0 | 0 | 63 | 0 | 0 |
| jinterface | 1.16 | — | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| kernel | 11.0.6 | 104 | 104 | 1997 | 387 | 12 | 92 | 0 | 0 |
| megaco | 4.9.2 | 65 | 65 | 2049 | 0 | 0 | 65 | 0 | 0 |
| mnesia | 4.28 | 31 | 31 | 844 | 0 | 0 | 31 | 0 | 0 |
| observer | 2.19 | 44 | 44 | 405 | 0 | 0 | 44 | 0 | 0 |
| odbc | 2.17.3 | 3 | 3 | 35 | 0 | 0 | 3 | 0 | 0 |
| os_mon | 2.12.2 | 8 | 8 | 94 | 0 | 0 | 8 | 0 | 0 |
| parsetools | 2.8 | 4 | 4 | 22 | 0 | 0 | 4 | 0 | 0 |
| public_key | 1.21.10 | 42 | 42 | 2820 | 0 | 0 | 42 | 0 | 0 |
| reltool | 1.1 | 9 | 9 | 146 | 0 | 0 | 9 | 0 | 0 |
| runtime_tools | 2.5.1 | 13 | 13 | 210 | 6 | 1 | 12 | 0 | 0 |
| sasl | 4.4 | 17 | 17 | 168 | 0 | 0 | 17 | 0 | 0 |
| snmp | 5.20.7 | 90 | 90 | 1540 | 0 | 0 | 90 | 0 | 0 |
| ssh | 6.1.1 | 43 | 43 | 597 | 0 | 0 | 43 | 0 | 0 |
| ssl | 11.8.1 | 78 | 78 | 1091 | 0 | 0 | 78 | 0 | 0 |
| stdlib | 8.1.3 | 98 | 98 | 2507 | 1195 | 36 | 62 | 97 | 11 |
| syntax_tools | 4.1.1 | 9 | 9 | 424 | 4 | 1 | 8 | 0 | 0 |
| tftp | 1.4 | 8 | 8 | 51 | 0 | 0 | 8 | 0 | 0 |
| tools | 4.2.3 | 16 | 16 | 379 | 0 | 0 | 16 | 0 | 0 |
| wx | 2.7.1 | 241 | 241 | 22493 | 0 | 0 | 241 | 0 | 0 |
| xmerl | 2.2.1 | 35 | 35 | 277 | 0 | 0 | 35 | 0 | 0 |

## Registration paths

Each column describes a separately measured profile. The union counts each MFA once. No single deployment is inferred from that union. Default is a fresh ProcessRuntime. Ledger adds OtpModules. Selected uses explicit Managed choices in a closed startup request. Host loads public C# component registrations with missing startup dependencies still unresolved. Catalog adds the public native providers to a fresh runtime.

| Module | API | Default | Ledger | Selected | Host | Catalog additions | Union | Verified | Known |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| application | 39 | 0 | 9 | 39 | 0 | 0 | 39 | 0 | 0 |
| application_controller | 46 | 0 | 6 | 0 | 0 | 0 | 6 | 0 | 0 |
| array | 50 | 0 | 0 | 50 | 0 | 0 | 50 | 0 | 0 |
| base64 | 13 | 0 | 0 | 13 | 0 | 0 | 13 | 0 | 0 |
| binary | 31 | 31 | 31 | 31 | 0 | 0 | 31 | 31 | 0 |
| calendar | 36 | 0 | 0 | 36 | 0 | 0 | 36 | 0 | 0 |
| code | 69 | 0 | 0 | 0 | 69 | 0 | 69 | 0 | 0 |
| dets | 64 | 0 | 0 | 0 | 64 | 0 | 64 | 0 | 0 |
| dict | 21 | 0 | 0 | 21 | 0 | 0 | 21 | 0 | 0 |
| digraph | 34 | 0 | 0 | 34 | 0 | 0 | 34 | 0 | 0 |
| digraph_utils | 18 | 0 | 0 | 18 | 0 | 0 | 18 | 0 | 0 |
| erl_anno | 19 | 0 | 0 | 19 | 0 | 0 | 19 | 0 | 0 |
| erl_comment_scan | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| erl_ddll | 18 | 0 | 0 | 0 | 0 | 1 | 1 | 0 | 0 |
| erl_internal | 14 | 0 | 0 | 14 | 0 | 0 | 14 | 0 | 0 |
| erl_posix_msg | 1 | 0 | 0 | 1 | 0 | 0 | 1 | 0 | 0 |
| erl_tracer | 4 | 0 | 0 | 4 | 0 | 0 | 4 | 0 | 0 |
| erlang | 351 | 351 | 351 | 351 | 0 | 0 | 351 | 83 | 13 |
| erpc | 33 | 0 | 3 | 33 | 0 | 0 | 33 | 0 | 0 |
| error_logger | 29 | 0 | 2 | 29 | 0 | 0 | 29 | 0 | 0 |
| erts_debug | 33 | 0 | 0 | 0 | 0 | 12 | 12 | 0 | 0 |
| erts_internal | 99 | 8 | 8 | 99 | 0 | 42 | 99 | 0 | 0 |
| ets | 76 | 0 | 0 | 76 | 0 | 51 | 76 | 0 | 0 |
| file | 69 | 0 | 0 | 69 | 0 | 0 | 69 | 0 | 0 |
| gb_sets | 42 | 0 | 0 | 42 | 0 | 0 | 42 | 0 | 0 |
| gb_trees | 31 | 0 | 0 | 31 | 0 | 0 | 31 | 0 | 0 |
| gen | 30 | 0 | 0 | 30 | 0 | 0 | 30 | 0 | 0 |
| gen_event | 44 | 0 | 0 | 44 | 0 | 0 | 44 | 0 | 0 |
| gen_server | 42 | 0 | 10 | 42 | 0 | 0 | 42 | 0 | 0 |
| gen_statem | 40 | 0 | 0 | 40 | 0 | 0 | 40 | 0 | 0 |
| io | 53 | 1 | 1 | 0 | 53 | 0 | 53 | 0 | 0 |
| kernel_refc | 8 | 0 | 0 | 8 | 0 | 0 | 8 | 0 | 0 |
| lists | 91 | 91 | 91 | 91 | 0 | 0 | 91 | 0 | 0 |
| logger | 77 | 0 | 26 | 77 | 0 | 0 | 77 | 0 | 0 |
| maps | 34 | 34 | 34 | 34 | 0 | 0 | 34 | 0 | 0 |
| math | 26 | 26 | 26 | 26 | 0 | 0 | 26 | 0 | 0 |
| orddict | 21 | 0 | 0 | 21 | 0 | 0 | 21 | 0 | 0 |
| ordsets | 21 | 21 | 21 | 21 | 0 | 0 | 21 | 6 | 0 |
| otp_internal | 3 | 0 | 0 | 3 | 0 | 0 | 3 | 0 | 0 |
| persistent_term | 7 | 0 | 0 | 7 | 0 | 7 | 7 | 0 | 0 |
| proc_lib | 39 | 0 | 39 | 39 | 0 | 0 | 39 | 0 | 11 |
| proplists | 22 | 22 | 22 | 22 | 0 | 0 | 22 | 22 | 0 |
| queue | 38 | 38 | 38 | 38 | 0 | 0 | 38 | 38 | 0 |
| records | 8 | 8 | 8 | 8 | 0 | 0 | 8 | 0 | 0 |
| rpc | 35 | 0 | 2 | 35 | 0 | 0 | 35 | 0 | 0 |
| scheduler | 6 | 0 | 0 | 6 | 0 | 0 | 6 | 0 | 0 |
| seq_trace | 9 | 0 | 0 | 9 | 0 | 0 | 9 | 0 | 0 |
| sets | 23 | 0 | 0 | 23 | 0 | 0 | 23 | 0 | 0 |
| string | 71 | 1 | 1 | 71 | 0 | 0 | 71 | 0 | 0 |
| supervisor | 24 | 0 | 14 | 24 | 0 | 0 | 24 | 0 | 0 |
| sys | 37 | 0 | 2 | 37 | 0 | 0 | 37 | 0 | 0 |
| timer | 36 | 0 | 0 | 36 | 0 | 0 | 36 | 0 | 0 |
| unicode | 22 | 0 | 0 | 22 | 0 | 0 | 22 | 0 | 0 |
| unicode_util | 20 | 0 | 0 | 20 | 0 | 0 | 20 | 0 | 0 |

Managed startup accepted 48 of 51 recognized choices together. The runtime assembly contains 2 BEAM resources. Source-owner checks cover registrations. Embedded helper use and callback dispatch still require managed-only execution tests.

Strict Managed-only startup selected 48 modules with no recorded violation through startup. No export invocation is implied.

- `code` needs selections for `beam_lib`, `code_server`, `erl_features`, `erl_prim_loader`, `filename`, `init`, `io`, `io_lib`, `os`, `zlib`.
- `dets` needs selections for `dets_server`, `dets_sup`, `io`, `io_lib`, `qlc`.
- `io` needs selections for `erl_parse`, `erl_scan`, `io_lib`, `net_kernel`.

## Original backend admission

1321 packaged primary images match the installed bytes and catalog digests. Preparation with RegisterCatalog and no separate driver or regex provider passed 1319 of 1321. The prepared images captured 541 primitive bindings. 47 bindings have no public C# registration in the measured union. All prepared images were disposed without publication or on_load. See [configured catalog validation](../../tools/Validation/Erlang.OtpCatalogValidation/README.md) for the additional providers.

- `erl_ddll` refused for `erl_ddll:demonitor/1`, `erl_ddll:info/2`, `erl_ddll:loaded_drivers/0`, `erl_ddll:monitor/2`, `erl_ddll:try_load/3`, `erl_ddll:try_unload/2`.
- `re` refused for `re:compile/1`, `re:compile/2`, `re:import/1`, `re:inspect/2`, `re:internal_run/4`, `re:run/2`, `re:run/3`, `re:version/0`.

## Dependencies

The original import tables contain 60727 edges, with 2 distinct imported signatures absent from the reference export tables. The machine report orders 1266 modules with registration gaps into 947 dependency groups. The following ranking measures the number of distinct original callers importing at least one unregistered signature. It omits dynamic calls and can include dormant paths.

| Missing dependency | Callers | Missing direct MFA | Prerequisite modules | Group |
| --- | ---: | ---: | ---: | ---: |
| io_lib | 358 | 68 | 5 | 95 |
| wxe_util | 238 | 33 | 6 | 96 |
| filename | 195 | 19 | 2 | 95 |
| os | 114 | 20 | 1 | 95 |
| wxWindow | 105 | 201 | 2 | 97 |
| wxEvtHandler | 88 | 7 | 1 | 96 |
| inet | 77 | 99 | 12 | 95 |
| filelib | 74 | 24 | 4 | 95 |
| re | 69 | 15 | 0 | 1 |
| erl_scan | 64 | 16 | 2 | 95 |
| erl_parse | 61 | 24 | 4 | 95 |
| init | 59 | 23 | 8 | 95 |
| wxEvent | 58 | 10 | 1 | 96 |
| wx | 52 | 23 | 4 | 96 |
| snmp_misc | 45 | 46 | 6 | 332 |
| wxControl | 43 | 184 | 3 | 98 |
