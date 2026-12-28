# Direct C# generation for OTP

## Reproduction

Run from the repository root in PowerShell 7.4+ with SDK 10.0.400. The oracle must be OTP 29.2.1 with ERTS 17.1.4 and the compiler-10.0.10 source included.

```powershell
& ./docs/validation/part-2750/direct-otp/run.ps1 -OtpCheckout ../otp -OracleBin $OracleBin -GeneratorTests -ObserveAtomOrder
```

Use `-WithTests` for the integrated host group, which adds 43 collection, Core Erlang and frame-validation cases to the focused generator and process cases.

[Standalone inputs](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/inputs.json) identify each reviewed source, included header, release BEAM, export and import. The [source manifest](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json) adds generated source digests, generator dependencies and each function's lowered calls. The [results](results.json) record only the tested executions. Assembly identities and allocation counters describe a particular build and machine.

## Compiler and XML extensions

The [assembler dictionary](assembler.md) adds 24 exports to the earlier [compiler type operations](types.md), [Unicode](data.md) and [XML](markup.md) profiles. Their reports separate the original OTP capture, the .NET execution of the original images, and the two managed builds. Historical reports retain their own inputs and manifest digests. The [latest comparison](assembler-history.json) records the specific assembly set and the focused host tests used to check the dictionary.

## Standalone scope

The standalone cohort covers 28 modules and 43 public non-metadata MFAs. It includes compiler opcode and BIF classification tables, XML text callbacks, SNMP filters, supervisor initialization and explicit and compiler-generated behaviour contracts. Every function is directly expressed over runtime terms in the managed OTP assembly. The original OTP images retain independent selection. The generated compiler pass library is used when emitting source. The standalone module bodies have no guest registry calls. Matching, guards, term construction and source error reporting use the ordinary C# runtime.

The two compiler modules illustrate why source calls and imports are distinguished. The original `beam_opcodes` image imports `erlang:error/2`. Its managed source preserves the bad argument class, reason, original arguments, file and line through source error capture. The original `erl_bifs` imports exact comparison after compiler optimization. The managed version checks exact argument types and values in source clause order. The synthetic behaviour function contributes its own inlined failure identity, while hand-written behaviour functions retain their file and line or explicit fallback.

## Source and license

The source tag is OTP-29.2.1 at 6c3c93a67d57d665c2fe204fcf587cb22eaf328f. The validation script compares 73 module sources, nine unique headers and the expansion sources `erl_internal.erl` and `erl_expand_records.erl` against this Git tree. The auto-generated `beam_opcodes.erl` comes from the matching release. Its upstream generator is `erts/emulator/utils/beam_makeops` and the opcode table is `lib/compiler/src/genop.tab`. The original modules and compiler machinery are distributed under Apache-2.0. The generated files identify their origin and retain source copyright notices where supplied. The existing OTP license remains in [licenses/OTP-LICENSE.txt](../../../../licenses/OTP-LICENSE.txt).

## Standalone evidence

| Execution | Calls | Exception stacks | Scope |
| --- | ---: | ---: | --- |
| Strict C# | 3,536 | 1,067 | Separate startup for each module, then all 28 together |
| Original BEAM on .NET | 3,536 | 1,067 | Hash-pinned images using the shared runtime |
| Isolated C# | 3,536 | 1,067 | Fresh stripped output, no BEAM engine, compiler, CLR model, embedded images or PATH |
| BEAM caller into C# | 73 | 30 | One successful non-tail call per entry and one failure per entry with a captured failure |

Each row compares exact return terms or exception class, reason and guest stack against the same OTP oracle. The direct corpus includes every generated entry, with literal heads, integer and float distinctions, large integers, proper and improper lists and bitstrings. Successful execution of a behaviour contract checks its callback list. This evidence covers no implementations of those callbacks. Child specification data alone exercises no supervisor process. Direct cases run in pairs of independent actor batches. The machine-readable results retain allocation and memory observations separately for each lane.

The connected run also exercises 18 independent compiler calls. The unmodified release images for `beam_call_types:will_succeed/3` and `beam_ssa:eval_instr/1` each supply six checks through `erl_bifs`. The OTP compiler suite supplies five `decode_entry/3` observations and one `decode_entries/3` observation through `beam_opcodes`. These counts are separate from the 73 linked API checks.

### Complete debug image admission

The [first failure and register state](full-suite-admission.txt) preserve the original rejection at PC 316 of `do_smoke/4` in `lib/compiler/test/beam_debug_info_SUITE.erl`. The [projection checks](../trace-projection/README.md) describe the permitted direct projection of the exceptional-entry registers and the negative mutations. The current runner requires the complete image compiled with `export_all` to prepare successfully.

The ordinary connected replay still uses the same two decoder endpoints and records both image hashes. The separate projection check also executes the six decoder observations against the complete image. Those calls do not exercise the distributed smoke test or every entry in the suite.

The script records all 21 standalone rejection controls. They cover unsupported syntax, private bodies, dynamic calls, changed exports, unreviewed imports, path traversal and source, header and image digests. The host checks cover explicit selection, mixed registration, wrong arguments, concurrency and source errors.

## Linked supervisor modules

The [linked inputs](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/linked-inputs.json) add 25 modules, 69 public MFAs and 25 private helper functions. These modules cover DETS, disk logging, Diameter, HTTP, FTP, Megaco, ODBC, runtime tools and the TLS and DTLS supervisor hierarchy. The two profiles total 53 generated modules and 112 non-metadata public entries.

| Observation per lane | Calls |
| --- | ---: |
| Direct callback and helper calls | 567 |
| Start, inspect and stop a supervisor | 17 |
| Attempt to start an already registered supervisor | 27 |
| Observe a child request through the generic server protocol | 70 |
| Total | 681 |

OTP 29.2.1, strict C#, isolated C# and the release BEAM callers on .NET use the same input rows. The .NET lanes call the selected managed supervisor, generic server and process libraries. All 681 results and 378 exception stacks matched in each lane. The first isolated run exposed 100 Diameter path differences. Their compiler file attributes preserve `base/` or `transport/`. The emitter now uses the verified filenames, and the host tests check all five locations.

The strict lanes admit each module with its explicit dependencies and refuse all 27 ways to omit a required dependency. The separate admission fixture supplies four BEAM images missing an imported MFA. A positive mixed case uses the managed ODBC application callback and a release `odbc_sup` image. Seventeen linked generator controls cover cycles, unsupported calls, missing and extra imports, callback errors, dynamic map keys and non-exhaustive cases.

The request observer handles `$gen_call` messages and returns the exact request term. Lifecycle checks compare initial children and counts, verify live process identities and stop the real supervisor. Each duplicate-registration result must contain the already registered PID before the report substitutes a marker for that PID.

The [results](results.json) separate application child declarations from registry calls. Automatic child creation can require other application modules, and `simple_one_for_one` appends request arguments to the child invocation. The linked tests do not start actual network, TLS, tracing or database workers. They do not establish complete application readiness.

## Recursive traversals and callbacks

The [traversal inputs](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/traversal-inputs.json) add ten public entries and fourteen private C# methods. The latter include the lifted anonymous function in `beam_utils`. The first three groups contain 57 modules and 122 public entries. The traversal generator runs three positive controls and rejects 25 unsupported inputs.

| Module | Public entries | Cases | Exception stacks |
| --- | ---: | ---: | ---: |
| `beam_flatten` | 1 | 132 | 68 |
| `beam_utils` | 2 | 321 | 114 |
| `ct_master_status` | 6 | 346 | 23 |
| `xmerl_b64Bin_scan` | 1 | 673 | 472 |
| Total | 10 | 1,472 | 677 |

Each full traversal replay uses these same OTP expectations. Strict and isolated C# use selected managed lists. The BEAM replay uses each original module with the managed lists dependency. The reverse combination uses all four generated modules and the release `lists.beam` image with shared native primitives. A separate BEAM caller observes fifteen non-tail calls including five exceptions. The host checks exercise 65,536 scanner tokens, callback order, private helpers, source continuations and an active `gen_event` manager with the Common Test handler installed, notified, queried and removed.

The first four-module comparison [retains the six mismatches](map-continuations-before.json) shared by managed callers and BEAM callers. All 1,472 result terms or exception classes and reasons matched. A failing mapping callback at the third or a later list element lost a frame. The two calls on line 2389 of `lists.erl` have distinct return addresses. Consecutive recursive returns can still be collapsed. The managed lists implementation now distinguishes the callback from the recursive continuation. A direct host regression checks failures at positions one through eight. The first comparison of long failing list comprehensions also distinguished the transform and recursive return sites. The emitter now preserves both.

`beam_utils:replace_labels/4` accepts an arbitrary fallback supplied by the caller. The manifest identifies the dynamic call separately. Its tests use captured terms, invalid functions, incorrect arity, external list functions and a host closure. The general behavior of arbitrary user callbacks depends on their selected implementations. The Common Test checks cover handler callbacks and registration. They do not start a distributed test controller.

The [nine existing host regressions](map-regressions.json) exercise list dispatch, deep and cancelled callbacks, original BEAM callers and map function keys. They ran separately from the focused generator group. To repeat them after `run.ps1 -GeneratorTests`, set `$Run` to that proof's output directory and run the following at the repository root.

```powershell
$selection = (Get-Content -Raw docs/validation/part-2750/direct-otp/map-regressions.json | ConvertFrom-Json).ExactCases
$parameters = @('--report', "$Run/map-regressions.json")
foreach ($name in $selection) { $parameters += @('--case', $name) }
dotnet "$Run/ordinary/bin/Erlang.Tests/release/Erlang.Tests.dll" @parameters
```

## Guards, exceptions and selected callbacks

The [fourth input group](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/control-inputs.json) adds 19 public entries and 11 private functions. Across all four groups the generator produces 61 modules with 141 public and 50 private functions. These four groups account for 64 C# outputs including the shared catalog, names and terms. The four generator checks reject 90 unsupported inputs in total. The fourth profile also has six positive controls.

| Module | Public entries | Calls per lane | Exception stacks | Selected dependency |
| --- | ---: | ---: | ---: | --- |
| `erl_bits` | 4 | 1,990 | 141 | `erlang` |
| `ftp_app` | 2 | 25 | 0 | `ftp_sup` |
| `megaco_config_misc` | 11 | 4,187 | 0 | None |
| `snmpa_error` | 2 | 608 | 0 | `ets` |
| Total | 19 | 6,810 | 141 | |

Each of the strict C#, original BEAM caller and stripped C# lanes matched all 6,810 OTP results, including 141 guest exception stacks. Each strict lane rejected all three omissions of a declared dependency. The FTP cases include three real lifecycle checks and three registered duplicates through the generated supervisor. They exercise application callbacks without starting FTP clients or opening network connections.

The bit-type cases include malformed records, unit bounds, conflicting fields, Unicode sizes, proper and improper lists, and caught throws versus escaping errors. Megaco uses arbitrary precision integers, floats, infinities and non-numeric inputs. The 570 named ETS cases cover empty, malformed, missing, invalid and installed SNMP reporter configurations. Reporter failures caught inside the guest and returned as data count as values. Configured callbacks are external inputs, so the test supplies a separate implementation for successful reports, throws and exits. This coverage does not certify the SNMP application or its default logging service.

The [source profile](source-profile.md) records the planning snapshots taken before this fourth group and after each of the next three groups. Run the profiling command there to inspect the current inventory and generated plans.

## Services, configuration and event handlers

[The service inputs](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/service-inputs.json) add 13 modules with 81 public entries and 15 private functions. Across the five plans the generator emits 74 modules, 222 public entries, 65 private functions and 77 C# files. The generator checks reject 122 unreviewed inputs, including 32 in this group. The service checks also accept nine valid controls. Each strict replay starts every service module with its dependencies, rejects 30 omissions of direct imports and then selects all thirteen modules together.

| Module | Public entries | Calls per lane | Guest exception stacks |
| --- | ---: | ---: | ---: |
| `alarm_handler` | 12 | 139 | 14 |
| `diameter_etcp_sup` | 4 | 44 | 21 |
| `diameter_sctp_sup` | 4 | 42 | 26 |
| `diameter_tcp_sup` | 4 | 42 | 26 |
| `et` | 6 | 114 | 90 |
| `logger_config` | 14 | 870 | 304 |
| `megaco_misc_sup` | 5 | 52 | 0 |
| `megaco_timer` | 3 | 3,429 | 1,482 |
| `megaco_trans_sup` | 4 | 47 | 0 |
| `mnesia_ext_sup` | 5 | 50 | 8 |
| `snmpa_misc_sup` | 8 | 41 | 20 |
| `snmpm_misc_sup` | 6 | 35 | 20 |
| `ssl_server_session_cache_db` | 6 | 236 | 68 |
| Total | 81 | 5,141 | 2,079 |

The service replay includes 4,128 direct calls, 867 ordered logger operations and three controlled snapshot failures. There are also 28 event-manager checks, three transport supervisor starts, eight other lifecycle checks, ten duplicate registrations, 47 child request observations and 47 scripted exchanges. The managed and original caller lanes share the selected dependencies. The event cases install, notify, query and remove an actual Common Test handler. The transport starts check the child names, current registrations, empty worker sets and returned identity. Scripted exchanges record complete request terms and run the reply protocol on live actors. They exercise restart and stop paths without opening sockets or contacting an external service.

The ten service host tests include active `gen_event` child startup, termination and restart through `mnesia_ext_sup`, TLS session tree insertion and numeric key equivalence, arbitrary precision timer backoff, logger overrides and source traces. During replay both the oracle and the C# runner set the primary threshold to `emergency`. Reporting reaches the real logger configuration, which filters the lower priority messages. Delivery to a configured logging backend, enabled transport workers and complete application startup remain outside this comparison.

### Failures retained from development

[Earlier observations](service-before.json) retain per-entry mismatches, representative complete results, raw report hashes and fixture hashes. They use the indicated earlier selections and inputs. Two early runs stopped at an overlapping Diameter registration. The completed twelve-module run had 4,200 exact results out of 4,263. Missing `logger_config:allow/1` surfaced when the alarm event called `error_logger:info_report/1`. Missing `logger_config:allow/2` changed the Megaco startup error while `proc_lib` tried to report it. Missing-owner tests still exercise both paths. With the selected generated module the startup error preserves the source `bad_return` and the rejected initialization arguments.

The first thirteen-module comparison matched 5,125 result terms or exception classes and reasons. Four alarm traces lacked the managed `lists:keydelete/3` helper and source position. Four logger comprehension traces were also incomplete. A subsequent run exposed the independent effect of persistent-term enumeration order. Deleting the proxy leaves an undefined cache entry. A valid override visited before it adds a suspended list constructor to the arithmetic error. The present corpus checks the stale proxy before inserting new overrides, then uses three more calls with a controlled invalid value at the first, second and third observed positions. Each VM verifies the position after the write and compares every frame with OTP. The eight malformed Mnesia option lists additionally check the comprehension and caller frames at lines 45 and 46, including the return continuation after a successful lookup.

### Managed list dependency

The supplemental list capture exercises `keydelete/3`, `keytake/3`, `keyreplace/4` and `keystore/4` on proper and improper lists, integer and floating keys, invalid positions, large indices and invalid replacement tuples. The original comparison matched all 2,464 values or error reasons, and zero of the 1,780 failing call stacks from the managed list implementation. The four corrected operations retain the public guard site or the recursive helper arguments, the reversed accumulator for `keytake`, and a single collapsed return continuation where OTP keeps one. The comparison checks the release lists image directly in the BEAM lane. The supplemental calls are kept separate from every generated module total.

Each of the strict, original caller and isolated lanes runs 17,640 generated-target cases with 4,342 guest exception stacks across the five plans. The list dependency adds 2,464 cases with 1,780 guest exception stacks per lane. The 88 connected calls, 18 compiler consumer cases and 1,472 original-lists traversal calls belong to separate checks. All figures count observed calls. They do not certify the full OTP distribution.

## Server, filter and cache calls

[The sixth plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/server-inputs.json) adds 12 modules, 57 public entries and 30 private functions. Across all six plans the generator produces 86 modules, 279 public entries, 95 private functions and 89 C# outputs. Format 6 retains a separate source graph, release import list and managed registry call list. The 102 distinct pinned source and header paths include the three dependencies changed for this group and the two compiler inputs. The release opcode input is checked separately. The server generator accepts twelve focused controls and rejects 36 unsupported inputs. This brings the six-group rejection count to 158.

| Module | Public entries | Calls per lane | Guest exception stacks |
| --- | ---: | ---: | ---: |
| `dbg_idb` | 3 | 42 | 0 |
| `dtls_connection_sup` | 5 | 81 | 44 |
| `logger_filters` | 4 | 3,630 | 2,358 |
| `logger_handler_watcher` | 7 | 92 | 26 |
| `megaco_sup` | 7 | 129 | 0 |
| `megaco_tcp_sup` | 6 | 89 | 18 |
| `mnesia_kernel_sup` | 3 | 44 | 20 |
| `ssl_admin_sup` | 3 | 32 | 18 |
| `ssl_client_session_cache_db` | 8 | 35 | 4 |
| `tftp_logger` | 4 | 77 | 21 |
| `tftp_sup` | 5 | 56 | 42 |
| `tls_dyn_connection_sup` | 2 | 53 | 43 |
| Total | 57 | 4,360 | 2,594 |

The two strict lanes start each server module individually, reject 33 omitted direct dependencies and then exercise the twelve together. The Beam lane selects their pinned release images and the same managed dependencies. All three lanes use a real local `rex` process, public ETS debugger storage, an ordered protected session cache, a registered logger watcher and an application controller. The controller loads the supplied SSL environment and unloads it after each case. A runtime logger threshold of `emergency` permits the TFTP wrappers to run their calendar and format conversions without sending lower-priority messages to a backend.

The cache cases distinguish a failed lookup inside `try` from a failure to match its successful result. ETS accepts a lookup using `{peer,2.0}` for the stored `{peer,2}` key in `ordered_set`. The source pattern requires exact equality. The resulting `try_clause` escapes the catch with the stored row and the source location at line 60. A real `erlang:append_element/2` callback and an invalid callback check the fold and its fallback.

The supervisor calls include three empty lifecycles, eight duplicate registrations, six startup rollbacks, 24 child request observations, 69 exchanges, four calls with live TFTP supervisors and twelve DTLS handshakes. The handshakes use an actor to receive the real supervisor request and reply with acceptance or refusal. On acceptance the actor must receive the options message from the same caller. Only proven process identities, monitored references and distinct positive TFTP identifiers are replaced with portable tokens. Full request terms, spawn options, returned values and guest stacks remain observable.

The oracle temporarily removes the application directory from the disposable VM's code path after loading each parent and its required preceding children. Each rollback checks the same absent worker as the explicitly selected .NET host. The Megaco parent starts both `megaco_misc_sup` and `megaco_trans_sup` before reaching the unavailable configuration worker. The TCP parent starts `megaco_tcp_accept_sup` before the unavailable connection supervisor. The report records the missing module, entry and all eight source frames for each rollback. These checks establish error propagation and cleanup. They do not exercise complete Mnesia, SSL, TFTP or Megaco application startup, working transport connections, distributed RPC, enabled log delivery or removal of an installed handler by `logger_server`.

### Initial failures and shared dependencies

[The earlier comparison](server-before.json) retains input and report digests, entry counts and complete mismatches for the first 4,354 calls. The initial replay harness also expected `ok` from `rpc:stop/0`. The source returns `stopped`. After correcting that check, 4,325 managed cases and 4,333 original caller cases fully matched. The managed defaulted map read now reports an optimized `badmap` at the enclosing function without an invented line. An improper generator tail retains one pending list constructor when an earlier row produced output. Both lanes now share the exact remaining arguments of `lists:prefix/2` at line 383 and the full supervisor child initialization chain ending at the apply site on line 1036. Both passed all 4,354 calls before the expanded rollback and numeric-key cases were added.

The supplemental list prefix capture checks 441 comparisons with 239 guest exceptions, including numeric type differences, unequal heads and invalid tails. The dedicated `net_kernel:monitor_nodes/1` check compares 54 calls in 29 sequences with caller-local subscription counts observed through `erlang:process_flag/2`. The original lane uses the pinned `net_kernel.beam` with registry import resolution and an explicit `erlang` selection. This exercises only `monitor_nodes/1`. Other network services and `monitor_nodes/2` remain outside this check.

Each lane exercises 22,000 generated-target calls with 6,936 guest exception stacks. The separate list key, list prefix and node monitor checks total 2,959 additional calls and 2,019 guest exception stacks per lane. The earlier connected and compiler consumer cases retain their independent counts. Review the per-entry observations and selected assemblies in [the machine-readable report](results.json) when assessing this scope.

The prior manifest has SHA-256 `79A25C07D40BD62DD39B37FC8F2E06E976230AB10CCEFB9A607E3693CF36B3CD`. Comparison of all 74 prior entries confirms identical source and image pins, 222 public entries, private functions, call graphs, dependency lists and generated module digests. Only the three shared catalogs of modules, terms and names changed among the prior C# outputs.

## Managers, tables and local state

[The seventh input plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/manager-inputs.json) adds fourteen modules, 47 public entries and 13 private functions. All seven plans together produce **100 selectable modules, 326 public entries, 108 private functions and 103 generated C# files**. The 120 distinct upstream source and header paths are checked against the OTP tag. The release opcode source has its own check. Format 7 includes the runtime helper for nested list traversal and checked integer conversion. Eleven positive controls and 30 new negative cases exercise the new syntax rules. The seven generator groups reject 188 invalid inputs in total.

| Module | Public entries | Calls per lane | Guest exceptions per lane |
| --- | ---: | ---: | ---: |
| `asn1ct_table` | 9 | 99 | 24 |
| `diameter_misc_sup` | 2 | 21 | 18 |
| `megaco_stats` | 10 | 153 | 69 |
| `mnesia_checkpoint_sup` | 2 | 21 | 18 |
| `random` | 8 | 653 | 188 |
| `snmpm_user_default` | 6 | 114 | 0 |
| `ssh_client_key_api` | 1 | 22 | 20 |
| `ssh_server_key_api` | 1 | 22 | 20 |
| `ssh_sftpd_file_api` | 1 | 22 | 20 |
| `ssl_crl_cache_api` | 1 | 22 | 20 |
| `ssl_dist_admin_sup` | 2 | 26 | 18 |
| `ssl_session_cache_api` | 1 | 22 | 20 |
| `tftp_app` | 2 | 22 | 0 |
| `wxDataObject` | 1 | 19 | 19 |
| Total | 47 | 1,238 | 454 |

Each strict lane also starts the fourteen modules individually and checks that omission of any of their 17 declared direct dependencies is refused. The two managed lanes and the original caller lane share the previously generated `mnesia_kernel_sup`, `ssl_admin_sup` and `tftp_sup` implementations. The Mnesia and TFTP lifecycle checks start empty supervisors, inspect them, then stop and verify removal. The three failure cases omit the final dynamic workers `diameter_sync`, `ssl_pem_cache` and `tftp` on purpose in both VMs. Each requires the same nested reason and eight guest frames. They test startup failure and cleanup. They do not cover working transport connections, distributed SSL, or an application with those workers installed.

The Diameter supervisor passes a named local function to `lists:map/2`. The release callback identity, index, arity and local operation are checked separately. The five SSH and SSL declarations supply behaviour metadata. Their tests compare callback order, optional callbacks and failure clauses. They do not exercise SSH authentication, certificate processing or session storage. The sole `wxDataObject:parent_class/1` clause always raises `{badtype,wxDataObject}`. All nineteen observations require that failure. No graphical host is started. The SNMP callbacks use the managed logging dependency with the threshold set to emergency.

### Failures, ordering and source locations

[The comparison history](manager-before.json) preserves the initial differences and the later repeated results. The first raw replay matched 1,210 of 1,224 generated observations and 1,208 original caller observations. Tail calls into ETS BIFs now retain the ASN.1 caller's source line on an exception. The non-BIF `ets:tab2list/1` keeps ordinary tail-call behavior. Nested table deletion uses an explicit stack of pending list tails and source frames. The host test goes 4,096 levels deep. The captured cases also check invalid nested rows and improper tails after observable deletes.

The raw counter observations exposed two independent sources of variation. A caught missing-table exception embedded in the reason included the escript caller. The oracle verifies both guest frames and the identity of every removed wrapper frame. It keeps the complete guest exception for comparison. Also, a `set` enumerates according to the VM's own table buckets. For each counter snapshot the test reads `ets:match/2` before invoking the module and requires that exact local order and values in the returned pairs. It independently requires the outer handles in the order obtained from the reversed matches, eliminating repeated keys by exact equality and then sorting. The cross-VM comparison retains the global counters and compares the pair values by counter name. It distinguishes integer and floating-point handles with equal numeric value, breaking equal-order ties by type only after checking the local sequence. The two handles carry different counter values.

An extended replay with a multiplier of `1 bsl 2100` exposed three additional arithmetic stack differences. The release image converts the guarded multiplier to a float before multiplying the computed fraction. The new source analysis checks the local fraction producer and the guarded integer operand. An unrepresentable integer now raises `badarith` at the conversion line before the multiplication BIF runs. The check covers both implicit and explicit state in the legacy `random` module. It makes no claim about `rand` or secure randomness.

The preceding manifest has SHA-256 `5000FD84AB4C5CDC14C354C8B211C29FB7467838F72EA0E37A9BD1F7D5626A3F`. Comparison of all 86 preceding module entries confirms unchanged input identities, generated module digests, 279 public entries, private functions, callback graphs and selected dependencies. Among the previous C# outputs only the three shared files for names, terms and registration changed.

The seven groups compare 23,238 generated-target calls and 7,390 guest exception stacks per lane. The 2,959 independent calls to the list and node-monitor dependencies include 2,019 more guest exception stacks per lane. The consumer and original-list checks retain their separate counts. The focused host command selects 61 cases.

## Compiler helpers, data structures and library callbacks

The [eighth source plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/library-inputs.json) adds 11 modules, 38 public entries and 92 private bodies. Format 8 describes **111 selectable modules, 364 public entries, 200 private bodies and 114 C# outputs**. There are 135 distinct files checked by Git blob identity against OTP-29.2.1. Two release-generated sources, `beam_opcodes.erl` and `asn1ct_eval_ext.erl`, have separate digest checks. For the latter the oracle needs the ASN.1 5.5.3 source directory in the release. Validation also compiles the OTP template generator, feeds it the pinned `asn1ct_eval_ext.funcs` and `asn1rtt_ext.erl`, then checks the resulting `asn1ct_eval_ext.erl` for SHA-256 `C2FDDFD1F6091B225AE4F6EADDA70B789927E9476A916EC960E6A64A2E6504AE`.

| Module | Public entries | Private bodies | Calls per lane | Guest exceptions per lane |
| --- | ---: | ---: | ---: | ---: |
| `asn1ct_eval_ext` | 2 | 0 | 284 | 40 |
| `beam_bounds` | 5 | 28 | 5,200 | 65 |
| `core_lib` | 2 | 25 | 194 | 77 |
| `dtls_listener_sup` | 5 | 0 | 28 | 5 |
| `eunit_autoexport` | 1 | 5 | 91 | 42 |
| `eunit_striptests` | 1 | 3 | 91 | 48 |
| `inets_sup` | 2 | 7 | 30 | 23 |
| `reltool_fgraph` | 13 | 11 | 74 | 30 |
| `sys_core_fold_lists` | 1 | 2 | 55 | 0 |
| `xmerl_sax_old_dom` | 3 | 7 | 105 | 45 |
| `xmerl_sax_simple_dom` | 3 | 4 | 105 | 45 |
| Total | 38 | 92 | 6,257 | 420 |

The oracle verifies each public export has a successful observation. It checks the direct source imports, including the map iterator calls and `maps:from_list/1` used by the original ASN.1 comprehension. The emitted C# filters entries directly. A host test therefore starts just this module with no additional selection. For the release caller the replay explicitly selects `erts_internal` and `maps`. The Core Erlang consumers select `cerl` together with `erlang` and `lists`. Across the new group the host verifies that 27 individual dependency omissions are refused and all 92 private bodies remain hidden. This selection check is separate from executing the captured calls.

### Callback and error validation

The [initial observations](library-before.json) record every mismatch from the first runnable comparison. All 6,257 values or exception reasons agreed. The managed bodies initially matched 354 of 420 guest exception stacks. Original BEAM callers with the same managed dependencies matched 382. The shared errors came from `lists:suffix/2` and `lists:foreach/2`. The former evaluates `length(List)` before `length(Suffix)` at line 413, which matters when both inputs are improper. The latter checks arity before entering `foreach_1/2`, then retains the callback continuation at line 2641. Independent list tests add 484 suffix calls and 132 foreach calls. Together they include 508 exceptions.

The source compiler now propagates release caller names through folded private functions, retains the caller of a failing length BIF and distinguishes a tail call through a fun from a call with pending work. The local-function table verifies twelve folded helpers and the four additional failure entries for partial Core Erlang lambdas. The release function table verifies 27 lifted callbacks. Non-tail recursion is also exercised by two 4,096-level host tests, one for nested Core Erlang cons cells and one for forms preceding a module declaration.

Several error terms include the function supplied to a higher-order operation. The [validation decoder](../../../../tools/Validation/Erlang.DirectOtpCompatibility/TraversalCapture.cs) enables six external Erlang callbacks only during the selected capture read. Five local identities from the expected stacks permit comparison only. The [admission checks](../../../../tools/Validation/Erlang.DirectOtpCompatibility/LibraryCaptureAdmission.cs) exercise ordinary decoding before and after each of eleven accepted examples. They require 22 ordinary refusals, eleven refusals by the earlier traversal profile, six wrong external arities, 25 identity or shape mutations and five denied invocations of inert local terms. Production serialization code is unchanged. Two deterministic captures produced SHA-256 `EA24B57DBED261C4C58C6707DB5C94574C7C8532ECA10B100D89F8969871FFEA`. Earlier diagnostic captures used the native map iteration order, which varied for the large ASN.1 fixture. The deterministic option orders external map encoding while all returned guest terms and stacks are still compared exactly.

The listener checks inspect live, absent, dead and stale processes. The service cases verify configuration and child specifications. No remote DTLS peer or HTTP daemon is required or claimed. The case counts cover the named APIs on this corpus. They establish neither full application startup nor the full OTP compiler suite.

### Totals through the eighth group

The first 100 module bodies and their complete module entries match the preceding 100-module manifest with SHA-256 `6208FDAB94C9FE9AF2F5E705009457334DABEF35668A52FC51830790B63D51FC`. Only the three shared generated files for terms, registration and module names change among the preceding outputs. There are 48 new rejected generator inputs, bringing the eight groups to 236. The eight generated groups compare 29,495 calls and 7,810 guest exception stacks per lane. The independent list and node-monitor checks compare another 3,575 calls with 2,527 guest exception stacks per lane. The connected consumer and original-list runs remain separate. The focused host group selects 73 cases. The integrated group selects 116.

### Validation environment

The previous 111-module results were collected from an isolated source checkout with SDK 10.0.400, OTP 29.2.1 and ERTS 17.1.4. Use a complete checkout when running `run.ps1 -WithTests`. The generator project links source files from `tools/Validation/Erlang.BeamCorpus`, and the existing test catalogue reads `examples/HelloHybrid/platform_demo.erl` during initialization.

An initial sparse checkout omitted linked build inputs. After restoring them from the tested tree, all projects built with zero warnings and zero errors in fresh output directories. The first host launch then stopped before executing any cases because the example directory was missing. Restoring the examples from the same tree allowed the 116 host tests and the isolated replays to run with those same binaries. The aggregate checks used the original captures and the full set of reports. The stripped release used `NoOriginal.targets` with SHA-256 `25F09A1B31BD2327B3058098E1A43C34E871256E8049894A12858926DDF6FF0C`.


## Compiler utility cohort

[The ninth plan](../../../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/compiler-inputs.json) adds the persistent directed graph in `stdlib` and the document formatter in `syntax_tools`. The 63 public graph entries use 50 private bodies. The 20 formatter entries use 30 private bodies. The callback table checks 24 local fun identities. The two modules together add 83 exports and 80 helpers to the generated catalogue, bringing its totals to 113 modules, 447 public entries, 280 private bodies and 116 checked-in C# outputs.

The [comparison with the previous cohort](Verify-Previous.ps1) checks all 111 preceding input and closure records as raw JSON bytes with LF endings and checks every corresponding generated body against its previous digest. The three shared files containing the module catalogue, atom constants and module names may change. The baseline manifest was format 8 with SHA-256 `CCF066D03901BD17D6427627A0487A16E172A5335E1DFCA315F102DFE41B3523`. The new compiler group adds 29 accepted lowering checks and 39 rejection checks. There are now 275 rejected inputs across the nine groups.

The graph capture exercises constructor options, exact numeric and composite keys, parallel edges, labels, self loops, cyclic and acyclic inputs, put and delete operations, traversal order, shortest paths, cycle detection, components, condensation, subgraphs, malformed graphs and a real external `maps:put/3` fold callback. Its 1,655 calls include 161 exceptions. The 1,642 formatter calls cover document alternatives, narrowing page and ribbon widths, indentation, empty documents, invalid terms and nested separators. They include 470 exceptions. The strict C# replay verifies each module separately, rejects eight missing dependencies, then exercises the pair with the selected C# helpers. A separate replay selects both original BEAM images with the same helpers. The stripped host uses the restricted build and empty PATH described above. All comparisons use exact guest values, exception classes, reasons and complete stacks up to the oracle harness boundary. The host group also covers a 4,096-character formatter input and a larger graph using a hash array mapped trie.

The formatter’s release-generated separator fun appears inside an expected guest error. The [compiler capture decoder](../../../../tools/Validation/Erlang.DirectOtpCompatibility/CompilerCapture.cs) admits one inert identity with its exact module, arity, index, old index, legacy identifier, 16-byte fingerprint and empty environment. The checks reject every independently mutated field, an external identity and invocation. The ordinary decoder must still refuse the sample both before and after this check. The graph fixture represents the only allowed executable callback by an explicit module, function and arity tuple and obtains it from the selected registry.

### Reproducing graph traversal order

Flat maps with atom keys use the VM's atom indices. A fresh OTP oracle in this release has the five graph vertices ordered `[c,b,a,d,e]`. The [capture](../../../../tools/Validation/Erlang.DirectOtpCompatibility/graph_capture.hrl) checks that independently with `maps:keys/1` before exercising any graph function. The controlled replay registers these same five atoms in the target runtime, checks their increasing indices and decodes the same ETF bytes inside its atom scope. It first verifies that all decoded arguments and expectations are exactly equal to the original capture. Physical key arrays for process-owned maps are created when the input maps are decoded. Starting the atom scope only at the moment of the guest call is too late. The harness keeps every observed traversal result in the order returned by the selected implementation. It never sorts the returned vertices, edges, components or paths.

The optional `-ObserveAtomOrder` switch runs a second process for each backend, with no atom pre-registration and the initial out-of-scope decode. These observational runs use the identical fixture. They write every difference to `Compiler-Ambient-{mode}.json` and return a nonzero comparison code when any term differs. The script records these counts separately, requires complete exception agreement and rejects discrepancies outside graph results. Only the explicitly initialized runs contribute to exact acceptance. Host programs that exchange terms across independent atom tables can still observe a different map traversal order.

The historical [raw reports](compiler-observations/README.md) retain three stages. The formatter originally coalesced distinct non-tail recursive continuations on one line. The first graph attempt also lost its caller on an optimized tail `map_get/2` failure and exposed a shared [maps fold error](../map-fold/README.md). The generator now gives distinct non-tail recursive call sites distinct continuation identities and retains the caller on that BIF failure. The fold fix belongs to the C# maps implementation.

### Static closure and candidate source evidence

The [source inspection script](Inspect-Closure.ps1) consumes an explicit runtime inventory, the live generator manifest and a compiled compiler-pass tool. It requires Python 3.10 or newer with the standard library, the selected OTP installation and vendored release images. From the repository root, use a new output directory.

```powershell
$inspect = './docs/validation/part-2750/direct-otp/Inspect-Closure.ps1'
$generator = "$Output/ordinary/bin/Erlang.CompilerPasses/release/Erlang.CompilerPasses.dll"
& $inspect -Inventory ./docs/remaining-work/otp-runtime-inventory.json -Generator $generator -OracleBin $OracleBin -Output ./artifacts/direct-closure
```

The profile independently reads every vendor image's imports, exports and source syntax. The dependency analysis groups strongly connected components and computes the first wave in which every remaining static import has a supplier. Missing exports block both the component and its importers. Every reachable source with a recognized layout is passed independently to the same validator, source reader and emitter, subject to the listed exclusions. A successful emission gives a source digest and explicit dependencies. This diagnostic path does not compile or install the output. Remaining runtime services, dynamic calls and callback behavior require separate checks. The [closure tables](compiler-closure/closure.md) identify the exact inventory and source manifest used for the recorded sample.

### Focused compiler utility verification

The [focused report](compiler-results.json) verifies each source plan, all 83 public entries, private bodies, release identities and callback sites. Managed, original BEAM and isolated managed each matched 3,297 calls and 631 guest stacks with the recorded initial atom order. The [separate ambient reports](compiler-observations/README.md) retain 50, 45 and 50 differing terms respectively. The [prior cohort check](compiler-previous-111.json) found every preceding module entry and generated implementation unchanged. The [twelve host checks](compiler-host-tests.txt) ran with empty PATH against the ordinary release libraries. The [isolated contents](compiler-isolated-assemblies.txt) were checked for execution assemblies and pinned resources.

The two captures of the compiler cohort produced SHA-256 `492B04F189485007F069E4266370A2BED3876BC0C874F346DB1034407F8A0AF5`. The new manifest has SHA-256 `3F7CEADC02D092D949F8ED390F1A7CDC7C4DB9C6CF6E12DD39CC11D7E70EE420`. The focused build used SDK 10.0.400 and one MSBuild worker. The independent report can be recomputed after collecting the compiler captures and replay outputs with `escript ./docs/validation/part-2750/direct-otp/report.escript --compiler $Output`. Use `Verify-Observations.ps1` to check the archived comparisons. The full reproduction script at the start of this document also rechecks the preceding groups.

The first invocation of the source inspection script encountered multiple installed dotnet hosts on PATH. The script now selects the first resolved command, or the explicit executable path supplied by the caller. The resumed analysis and a second execution in a fresh directory both used the selected SDK. The source inventory SHA-256 was `97D378265F260DA2D0EF03BC3B9FEE10A1DDA8FCFF3DB90A25EA9043475073C5`. The [previous graph](compiler-closure/previous-closure.json) combines that inventory with the 111-module manifest. Its optional assumptions cover `sofs`, `cerl`, `cerl_trees` and `cerl_clauses`. No generated source overlapped a registered or assumed port. There were 70 additional candidates with 1,385 public entries across three static dependency waves. The [current graph](compiler-closure/closure.json) includes the two compiler utilities and leaves 68 candidates with 1,302 entries in three waves. None of the 35 cyclic groups have a closed dependency set. Ten modules are included only at the registration metadata level. Both generated controls reproduced their exact output digests. The other 58 candidates still need work before source generation, compilation and execution checks.

## Combined verification through the compiler utilities

The [combined execution report](results.json) covers the nine profiles through `graph` and `prettypr`. The combined verification used the source pins, generator and three execution modes described above. It includes 128 passing [host cases](compiler-host.json). The 275 generator rejections are counted separately from guest execution.

| Execution mode | Generated module calls | Guest exception stacks | List and node helper calls | Helper exception stacks |
| --- | ---: | ---: | ---: | ---: |
| Managed | 32,792 | 8,441 | 3,575 | 2,527 |
| Beam | 32,792 | 8,441 | 3,575 | 2,527 |
| Isolated | 32,792 | 8,441 | 3,575 | 2,527 |

The generated profiles contain 113 distinct module names and 447 public entries. Each mode used the same inputs. Case totals count each fixture once per mode. The helpers cover seven list entries and one node monitor entry. The two connected consumer suites, traversal with the original lists module, and ambient graph observations are separate runs. The [maps fold checks](../map-fold/README.md) have their own fixture and scope.

An independently initialized atom table reproduced the graph oracle order. The separate ambient observations retained 50, 45 and 50 unequal graph terms in Managed, Beam and Isolated order. The report records those raw observation counts alongside the controlled runs. These focused comparisons do not establish full OTP equivalence.

### Collections host timeout

One earlier run passed 127 of 128 host cases. The original BEAM collections observer reached the actor command timeout. [The observation record](compiler-host-observation.json) includes its stack and hashes for the original report, the independent check and the repeated group. The ten-second actor deadline applies to a command inside the case. Preparation and disposal also contribute to the elapsed time shown for the complete test.

The focused rerun and the full host group used the same assembly and unchanged deadlines. The same case passed independently and took 8,568 ms in the repeated group. All 128 selected host cases passed together. The three differential replays used the original builds and captured inputs. The isolated phase resumed with the same checked-in replay functions after the host interruption. The timeout is recorded separately from the controlled graph comparisons.
