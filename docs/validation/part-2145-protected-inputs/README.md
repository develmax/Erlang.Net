# Part 2145 — Protected arguments and deferred projections

Base 441ddd18725cfca637d2a74c8572c357bd7f03f4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. C# compiler SHA-256 ED2113A60E0813B92255EF2342A0C66BAB501BBC6CD605C8B06D3A78477F18A6. Local SDK 10.0.400 and runtime 10.0.11 on 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2144 residual paths](package/byte-check.json) | 7 | 22 | 0 | 0 | 10.527 |
| [Prior matches](controls/byte-check.json) | 106 | 0 | 0 | 0 | 17.981 |

New complete files include diameter_peer, diameter_stats, mod_auth_dets, mod_auth_mnesia, mod_responsecontrol, logger_disk_log_h, tftp_binary. The two manifests cover 135 different paths. 113 matched, including all original twelve, the entire 48-file scout and the assembly control prim_eval. No previously equal file was lost. A further 1,231 release paths were outside the run.

## Comparison and diagnostics

Both reports were checked by reading the complete original and newly compiled files and comparing all bytes. The target comparison used independent output directories, distinct source and generated roots, and no compiler-result cache. The reference disassembly was reused with rank-opcode-differences.eval. [Function deltas](delta.json) count 406/668 normalized reference bodies against 264 on the parent and 0 losses within the 29 paths. See [first differences](differences.tsv) and [groups](groups.json) for residuals including extra local definitions. The groups are diagnostic leads.

The first [typed comparison](initial/typed/report.json) failed during mod_auth_mnesia compilation. Tuple scheduling used a deferred closure entry as a dense label index. Resolve the entry through the same mapping as the closure table before comparing block identities. The [retry](initial/deferred/report.json) matched the complete file. In [paired](initial/paired/report.json), tftp_binary had matching normalized instructions but its Type table and Code indexes still conflated an octet-aligned binary with a match context. The type now follows the is_binary proof. Record defaults use the constructor source position, including nested calls. Explicit and wildcard overrides retain their own positions.

## Execution and regression

[Windows ERTS](native/results.json) loaded and executed 13 pairs, covering ten release modules and three independent fixtures. The probes exercise record creation, protected argument order, filtered projections, binary slicing, isolated DETS lookups, invalid input and error propagation. They leave external servers, OS drivers, live network operations and complete module behavior unverified.

[Initial checks](initial/) retain the new test's failure on the parent, a duplicate C# method name, the deferred entry exception, two outdated source bindings and intermediate comparisons. [Selected compiler checks](selected-tests.txt) passed 1361/1361. SDK layout, [source admission](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) checked. Only checksums changed in workflows. The cumulative full regression baseline remains Part 2129. The connected gate and uncached 1,366-file acceptance remain pending. Automatic inline cost estimates remain approximate.
