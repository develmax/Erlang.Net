# Part 2144 — Protected folds and filtered traversals

Base 195b6cc42031c89d664a6fb2901bbf66e43f3f22. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. C# compiler SHA-256 A48D248329F6CF52F1F198D2A25FDDF485E0EB0876692969F4725509419ACC21. Local SDK 10.0.400 and runtime 10.0.11 on 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2143 residual paths](package/byte-check.json) | 8 | 29 | 0 | 0 | 15.805 |
| [Prior matches](controls/byte-check.json) | 98 | 0 | 0 | 0 | 17.927 |

New complete files include httpd_acceptor, logger_config, logger_proxy, mnesia_text, sasl, systools_lib, snmpa_set, wxe_master. The two manifests cover 135 different paths. 106 matched, including all original twelve, the entire 48-file scout and the assembly control prim_eval. No previously equal file was lost. A further 1,231 release paths were outside the run.

## Comparison and diagnostics

Both reports were checked by reading the complete original and newly compiled files and comparing all bytes. The target comparison used independent output directories, distinct source and generated roots, and no compiler-result cache. The reference disassembly was reused with rank-opcode-differences.eval. [Function deltas](delta.json) count 414/818 normalized reference bodies against 331 on the parent and 0 losses within the 37 paths. See [first differences](differences.tsv) and [groups](groups.json) for residuals including extra local definitions. The groups are diagnostic leads.

The [first build](initial/lifted/report.json) retained the wrong order of capturing local callbacks in mnesia_text. The [second comparison](initial/services/report.json) still trimmed one slot too many after the protected initializer in httpd_acceptor. The result occupies the former catch slot until the next call. The [selector comparison](initial/selectors/report.json) exposed two late frame rewrites in logger_config. The isolated gates build logged simplification passes for diagnosis. The final build uses the ordinary project inputs. Explicit handling of inlined clause failures retains a common zero frame. Results delivered to a shared continuation keep their reservation across a sibling call. Lifted functions retain a first-argument save only with a verified unary signature and a remaining live capture.

## Execution and regression

[Windows ERTS](native/results.json) loaded and executed 10 pairs, covering eight release modules and two independent fixtures. The probes exercise record state, exported callbacks, sorted and discarded comprehensions, malformed input, local BIF shadowing, invalid options and error propagation. They leave external servers, OS drivers, live network operations and complete module behavior unverified.

[Initial checks](initial/) retain the new test's failure on the parent, a C# initializer syntax error and intermediate comparisons. [Selected compiler checks](selected-tests.txt) passed 1311/1311. SDK layout, [source admission](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) checked. Only checksums changed in workflows. The cumulative full regression baseline remains Part 2129. The connected gate and uncached 1,366-file acceptance remain pending. Automatic inline cost estimates remain approximate.
