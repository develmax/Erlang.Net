# Part 2146 — Guarded list cursors and handler scopes

Base d696293b7143e1df218290626f4cf86758d8ec7a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. C# compiler SHA-256 66299BD6C5AE0BDFD6EE8A94636ADF10BCC72601153123B25F4CD8F62054B15A. Local SDK 10.0.400 and runtime 10.0.11 on 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2145 residual paths](package/byte-check.json) | 7 | 15 | 0 | 0 | 7.508 |
| [Prior matches](controls/byte-check.json) | 113 | 0 | 0 | 0 | 13.802 |

New complete files include diameter_dict_scanner, diameter_lib, httpd_sup, mod_log, file_server, standard_error, versions. The two manifests cover 135 different paths. 120 matched, including all original twelve, the entire 48-file scout and the assembly control prim_eval. No previously equal file was lost. A further 1,231 release paths were outside the run.

## Comparison and diagnostics

Both reports were checked by reading the complete original and newly compiled files and comparing all bytes. The target comparison used independent output directories, distinct source and generated roots, and no compiler-result cache. The reference disassembly was reused with rank-opcode-differences.eval. [Function deltas](delta.json) count 288/475 normalized reference bodies against 213 on the parent and 0 losses within the 22 paths. See [first differences](differences.tsv) and [groups](groups.json) for residuals including extra local definitions. The groups are diagnostic leads.

The [initial columns](initial/columns/report.json) had all 22 diameter_dict_scanner functions matching under normalization. The Type table still lacked the lower bounds created by preceding guard tests. Preserve those bounds with the original term type. Success clauses no longer bind names inside sibling catch patterns. A handler with an outer binding still checks equality. The [projected call](initial/list_result/disasm-error.log) used a mismatched layout for a lifted closure in diameter_lib. ERTS could load the file but beam_disasm could not resolve its label. Use the same lexical identity and deferred lookup in both layouts. The [callback comparison](initial/callback/report.json) found a different order of two closure definitions in file_server despite matching normalized bodies. Preserve definition order independently of fun creation order.

## Execution and regression

[Windows ERTS](native/results.json) loaded and executed 8 pairs, covering seven release modules and one independent fixture. The probes exercise closed and exported list cursors, malformed UTF input, short-circuit failure, catch binding, dynamic callbacks, scanning and error propagation. They leave external servers, OS drivers, live network operations and complete module behavior unverified.

[Initial checks](initial/) retain the new test's failure on the parent, a duplicate C# record name, operator-name errors, the layout failure and intermediate comparisons. [Selected compiler checks](selected-tests.txt) passed 1384/1384. SDK layout, [source admission](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) checked. Only checksums changed in workflows. The cumulative full regression baseline remains Part 2129. The connected gate and uncached 1,366-file acceptance remain pending. Automatic inline cost estimates remain approximate.
