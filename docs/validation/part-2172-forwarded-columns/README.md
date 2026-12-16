# Part 2172 — Forwarded arguments and closure result types

Base fc5f1144ef7b68aaa80bc5ccc2e5f922bf26c3d2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 E1A0AC85A83646AA4ADFF2EF92AC9EDB87FF3CC3EDB2CB12A0237663BCF0847B, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, 12 paths](initial/baseline/report.json) | 0 | 12 | 0 | 0 | 14.333 |
| [Final sample](package/byte-check.json) | 12 | 0 | 0 | 0 | 13.842 |
| [Earlier matches](controls/byte-check.json) | 781 | 0 | 0 | 0 | 234.330 |

New whole-file matches are sys_core_fold_lists, dialyzer_cl_parse, gen_tcp, reltool, snmp_standard_mib, snmpm_conf, ssh_lsocket, ssh_shell, ssl_alert, ssl_session, erl_internal, ex_notificationMessage. No control losses, including the earlier 12, the next 48, the following 72, three additional paths, gains from Parts 2149–2171 and 535 further matches from Part 2159. prim_eval uses the assembly input. Total 793 equal on 793 distinct paths. These results exclude 573 paths. Each invocation used fresh output and no cached compilation results. The final controls used two workers. An independent byte comparison checked every outcome and recorded hashes and sizes for both images.

The [1,366-file diagnostic census](../part-2161-guarded-scans/census/README.md) used the earlier Part 2159 compiler. Full acceptance is pending.

## Instructions and behavior

[Normalized functions](delta.json) increased from 175 to 307 of 307 on the twelve selected modules, with 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include additional definitions.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 17 pairs. The release checks cover error exits, invalid families, alerts, session expiration, message handling, supervisor absence, debug formatting, option parsing, callback arguments and BIF classification. No sockets, GUI or services are required. Five independent programs check closure placement, captured and shadowed variables, dynamic calls, short circuiting, bad maps, invalid generators, effect results and differing retry limits. Behavior compares output bytes and exit status. All images passed their assertions. Strict instruction matches including raw labels were 10/16 forwarded_ref, 6/7 applied_queries, 0/8 map_continuation, 4/6 key_effect and 9/10 forwarded_limit. These fixtures are outside the release cohort.

## Failures and recovery

- [First integrated group](initial/f/report.json) exposed a missing test_heap opcode before the closure allocation operands. The [loader](initial/f/load.log) rejected fmt_kv/1. Partial diagnostic retries encountered unreadable input and exclusive file creation. A separate output directory preserved the five readable inputs. The final implementation reuses the existing closure allocator.
- [Build g](initial/g-build.log) had incorrectly qualified property references. The direct property accesses were restored. Run h still passed the effect result as the final call argument. Restore the source literal in X0 before entering the continuation. The final forwarded singleton needed the ordinary straight-line path as well as the general emitter.
- [Intermediate controls](initial/overlap/controls/report.json) lost diameter_lib and ct_config_xml on the first 12/12 build. The OTP SSA and assembly listings narrowed this to typed versus opaque callback results. Reuse the existing declared-reference path. Keep its swap for annotated results. Place an opaque reference directly in the outgoing register when the annotation cannot intervene.
- The original native Dialyzer assertion expected an error despite supplying a valid BEAM as input. The corrected check requires the command, option record and exact path. The harness initially used a decoder without an external function factory. Use the existing export-aware reader. The [parent check](initial/decoder-parent.log) then failed the new query trim assertion. The first [selection](selected-tests.txt) ran 868 cases. The terminal closure assertion and unconfigured decoder failed and the protected try case timed out. The [affected cases](affected-tests.txt) reran 91 cases including these failures. All 868 distinct cases passed across the initial and affected checks.

SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in workflows. Part 2129 remains the full regression baseline. A final connected regression and uncached 1,366-path comparison are pending. Automatic inlining budgets remain approximate.
