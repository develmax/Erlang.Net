# Part 2185 — Redundant branches on exact predicates

Base b5db9e4c771436b56cec7b5fdb4257dc873705de. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 55E86E1E301611FE59CECFDA08D37986EF18618A0B74BED8FDE453AE1B701368.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2184 parent](initial/baseline/report.json) | 10 | 38 | 0 | 0 | 25.205 |
| [Fresh candidates](package/byte-check.json) | 10 | 38 | 0 | 0 | 23.230 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 38.820 |
| [Related parent](extra-before/byte-check.json) | 0 | 8 | 0 | 0 | 72.540 |
| [Related final](extra-after/byte-check.json) | 0 | 8 | 0 | 0 | 74.748 |

The 48 candidates are unchanged. The ten matching images are unchanged. No whole-file gains or losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The additional 150 controls come from erts, kernel, common_test, stdlib, compiler, ssl and inets. With the eight related inputs the total is 295 equal and 46 different on 341 distinct paths. 1,025 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2184. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 874 to 878 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded four pairs in isolated VMs. The release probes cover disabled history, invalid doclet commands, and SNMP table callbacks without database access. The fixture covers numeric exactness, list and tuple equality, inverted returns, effectful branches and badarg. The private release predicates were compared at the instruction level. Helper and label layouts still differ in the independent fixture.

[Related functions](extra-after/delta.json) rose from 592 to 596 of 1695, 0 lost. [Extra loading checks](extra-after/native.json) exercise module_info only.

[Initial build](initial/a-build.log) reported CS0136 on the literal pattern name. Renaming it unblocked compilation. The [first comparison](initial/b/report.json) identified two improved tuple comparisons. [Reusing entry call comparisons](initial/c/report.json) also optimized string matches in edoc_doclet. The extended comparison gained basic_html/0 in ct_logs and ct_master_logs, is_exported/1 in edoc_layout, and check_status/3 in snmp_framework_mib. The comparison now agrees in logger_formatter and erl_lint but list extraction and input tuple proofs still differ. cover and test_server still branch on atom results. The [parent regression](initial/parent-focused.json) checks selector evaluation, exact predicates and effectful arms. [Selected tests](selected-tests.txt) passed 502/502. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
