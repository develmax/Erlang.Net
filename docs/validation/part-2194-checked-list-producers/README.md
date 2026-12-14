# Part 2194 — Checked list producers and delayed projections

Base 0733f0e96ac00b159fd6e746951623e1244d594d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 05FE20010245A8559AD2122FAB844455F44F193BFC428F0E9C285C13C178B247.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2193 parent](initial/baseline/report.json) | 15 | 33 | 0 | 0 | 32.348 |
| [Fresh candidates](package/byte-check.json) | 16 | 32 | 0 | 0 | 23.873 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 40.174 |

The 48 candidates are unchanged. dialyzer_plt joins the fifteen earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 301 equal and 32 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2193. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 987 to 1016 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for six pairs in separate single-scheduler VMs. The release probe creates an empty PLT, checks membership and lookups before and after insertion, deletes it and queries a missing file. The changed dir_or_file/1 in pubkey_os_cacerts remains different. A second release pair verifies load/1 on a missing local path. The four synthetic fixtures exercise body matches, improper generators, effect order, exact key grouping, alias equality and short-circuit failure. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[First iteration](initial/a/delta.json) closed the 29 remaining functions of dialyzer_plt. The first package build removed redundant dispatch calls that could bypass eligibility checks. [First focused run](initial/first-build/focused-155.json) passed 702/703 across six groups. The independent scan retained the next key across calls instead of rematerializing a singleton after the last effect. The correction excludes resolved throw, exit and error edges from the return set and keeps all calls. The failed case and dependencies were rerun with that correction. The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 13/13. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
