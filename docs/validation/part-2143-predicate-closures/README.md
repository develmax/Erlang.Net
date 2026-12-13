# Part 2143 — Predicate closures, mixed frames and selective receive

Base 10eb13b501916427d074390db91170e8ead3bba3. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. C# compiler SHA-256 F66655FA5CDDF0A7BEE2F7D2158C9C21CE4DD9754A5E99DF98D7AAEA48E77EF7. Local SDK 10.0.400 and runtime 10.0.11 on 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2142 residual paths](corrected/byte-check.json) | 10 | 37 | 0 | 0 | 17.747 |
| [Prior matches](retained/byte-check.json) | 88 | 0 | 0 | 0 | 16.305 |

New complete files include core_lib, eunit_listener, httpd_log, global_search, raw_file_io_deflate, mnesia_event, mnesia_snmp_hook, sasl_report, error_logger_file_h, error_logger_tty_h. The two manifests cover 135 different paths. 98 matched, including all original twelve, the entire 48-file scout and the assembly control prim_eval. No previously equal file was lost. A further 1,231 release paths were outside the run.

## Comparison and diagnostics

Both reports were checked by reading the complete original and newly compiled files and comparing all bytes. The target comparison used independent output directories, distinct source and generated roots, and no compiler-result cache. The reference disassembly was reused with rank-opcode-differences.eval. [Function deltas](delta.json) count 547/1034 normalized reference bodies against 420 on the parent and 0 losses within the 47 paths. See [first differences](differences.tsv) and [groups](groups.json) for residuals including extra local definitions. The groups are diagnostic leads.

The [predicate run](initial/predicates/report.json) agreed on 33 core_lib bodies but disagreed on the file. The [selection run](initial/selections/report.json) had the same problem for all 15 bodies in raw_file_io_deflate. Core definition order is independent of lambda table insertion. The [stream run](initial/streams/report.json) still numbered the saved counter in eunit_listener as an incoming argument after its X register had been overwritten by a GC BIF. Mixed frames now retain the SSA reservation order.

## Execution and regression

[Windows ERTS](native/results.json) loaded and ran 13 pairs covering each new match, mnesia_text and two independent fixtures. The probes include application errors, unknown messages, guard and timeout behavior, event counters, deferred log construction, owner checks, list iteration, malformed input and a term stream. The event sink and input file are validation fixtures. The probes do not establish all behavior of the modules.

[Initial checks](initial/) include the regression against the previous compiler and the [list tail failure](initial/focused-465.log). The singleton fast path was dropping a proven proper-list annotation on a filter result. It now defers to the ordinary typed selector. Of 1224 [selected compiler checks](selected-tests.txt), 1223 passed initially. The [dependent rerun](corrected-focused.json) passed all 29 cases including the original failure. All 1224 distinct cases passed across the two runs. SDK layout, [source admission](source-admission.json), [resource](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) checked. The binding verifier rejected reuse of an output filename and passed with a fresh path. Only pins changed in workflows. Part 2129 is the previous complete immutable regression for readiness. The next connected gate and fresh 1,366-file acceptance remain pending. Automatic inlining costs remain approximate outside the measured cases.
