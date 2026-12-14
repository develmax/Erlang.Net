# Part 2187 — Checked projections and list construction

Base 8833cde178f1090190ab71916c0bdec30aecac8a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 884F1406B49D0E08D5A0C471E82672196B60D3C5B1E6F9097F16FC8C5242EF65.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2186 parent](initial/baseline/report.json) | 10 | 38 | 0 | 0 | 33.986 |
| [Fresh candidates](package/byte-check.json) | 11 | 37 | 0 | 0 | 24.960 |
| [Fresh controls](controls/byte-check.json) | 331 | 0 | 0 | 0 | 42.416 |

The 48 candidates are unchanged. snmp_generic_mnesia joins the ten earlier matches with no losses. All 331 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 196 other files from erts, kernel, common_test, stdlib, compiler, ssl, inets, snmp and mnesia. Total 342 equal and 37 different on 379 distinct paths. 987 paths are outside this run, including 471 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2186. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 882 to 900 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe executes table_func/2 and table_func/4 on non-persistent operations, with a negative function_clause case. No live database was accessed. Independent fixtures exercise numeric and non-numeric offsets, singleton shape failures, duplicate keys, head errors, element bounds, invalid record values, numeric equality including float zero, and effect ordering. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[Initial build](initial/a-build.log) reported CS0111 due to an existing method name. After separating the method names, [27/28 functions](initial/b/report.json) matched. A dominating numeric assignment within an if arm was missed on the forwarding path. The [next iteration](initial/c/report.json) extended the existing per-arm proof to if and restored 28/28 plus all file bytes. The [parent regression](initial/parent-focused.json) checks lookup frames and offset proofs. [Selected tests](selected-tests.txt) passed 615/615. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
