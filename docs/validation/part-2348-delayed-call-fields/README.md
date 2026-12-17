# Part 2348 — Delayed tuple reads for outgoing arguments

Base 2652a63647497dd7ef6f518a2d2ee1abaf5ea485. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a07a60fc6379ed9970cc06b3f7081bd88784816b6ff7b7e3810f7d92d59770ab. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2347](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 26.104 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 26.465 |
| [Focused controls](controls/byte-check.json) | 54 | 0 | 0 | 0 | 20.684 |

[First attempt](initial/first/controls/report.json) had 152 Equal and 1 Different across 153 controls in 250.237 seconds, with no rejections. The same 48 candidates had 40 Equal and 8 Different in 29.063 seconds. All 131 focused cases and the protected-try case passed. The [whole-module test](initial/first/focused-single.json) failed on beam_tuple_result_append_probe. The [new regression](initial/first-return.json) isolates the missing Y3/X0 exchange before trim. Expanding returned records also changed dtls_socket emulated_socket_options/2. Restrict expansion to record arguments of outgoing calls and compare the affected controls, including the restored dtls_socket. The other 99 controls were only measured on the first build.

94 of 102 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1490 to 1492 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). ct_conn_log_h init/1 keeps a single tuple alive and reads the second field after constructing the outgoing record. terminate/2 creates the callback before reading the uncaptured list. See the independent [assembly](native/fixture-reference/late_fields.S) and [direct output](native/package/late_fields.gen).

The [parent failure](initial/parent-focused.json) reproduces the early field read. The negative case reads the captured field before creating the fun. An initial diagnostic collided with existing output after adding the record and shared-field cases. The [original error](initial/initial-fixture/disassembly/fx-diagnose.log) was preserved and only disassembly was repeated with empty destinations. The [selected tests](combined-tests.json) passed 51/51. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover independent and captured fields, tuple and record arguments, messages, bad input and a default value. The [public probe](native/public/results.json) calls ct_conn_log_h init/1 and terminate/2 and monitors the release of a read-only file descriptor. The [dtls_socket probe](native/options/results.json) compares empty and overridden socket options, negative and positive active settings, and rejection of malformed records on the reference, regressed and restored images. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
