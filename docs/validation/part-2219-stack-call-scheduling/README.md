# Part 2219 — Call scheduling with stack arguments

Base f971cf8e4a016e7c6f3152c7b115f9aa55eadf69. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 E423D83D4680AE0DDDA90F922631A7D71BA8DCEAC7C144CC899BBB7821B0878B. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2218 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 21.594 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 22.424 |
| [Fresh controls](controls/byte-check.json) | 242 | 0 | 0 | 0 | 102.055 |

Independent reads checked 290 distinct whole files. 268 match and 22 differ. No whole files gained or lost. The remaining 1,076 paths are outside this run. Selected controls include 242 modules with projection loads followed by a trim or a prior regression in the retained Part 2211 disassembly of candidate controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1217 to 1221 of 1649 reference functions, 0 lost. Changed modules include application_master, diameter_capx, diameter_dist, diameter_make, diameter_reg, diameter_sync, edoc_macros, erts_code_purger, megaco_binary_term_id_gen, tls_record_1_3. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded four pairs in isolated VMs. Tests exercise registry subscription, delivery, upgrade and process exit, dictionary flattening, EDoc section and type expansion and an independent program with repeated inputs, register aliases, nested results, a projection and list construction. [Seven additional pairs](native/extra/package-native.json) exercise application start type, binary capability conversion, rejected routing and TLS input, sync timeouts and term ID decoding. The code purger check only compares module exports.

The [initial compiler build](initial/package-build.log) failed with CS0136 and CS8604 from a colliding local variable. Renaming the destination resolved both diagnostics. The first extended diagnostic encountered eexist on an existing disassembly. [Fresh output](initial/extended/stack_call_probe.gen) preserves the earlier result. The first working build passed 491/492 cases. [One fixture](initial/stack-order/focused-single.log) and [three of 280 controls](initial/stack-order/controls/report.json) exposed an incorrect reload order. The earlier candidate comparison took 24.89 s (26 Equal, 22 Different), controls 112.473 s (277 Equal, 3 Different). Both had zero Unsupported or SourceRejected. A trim can renumber Y slots after sorting. Restricting the late partial order to one stack read and independent constants restored wxAuiNotebook, wxControlWithItems and wxSizer. The affected controls include all three. The other 38 controls and protected-try case belong only to the initial build. Synthetic file bytes are outside the release comparison.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 199/199. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
