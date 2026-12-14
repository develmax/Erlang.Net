# Part 2184 — Mixed constructor columns and protected argument construction

Base 5da55c1123f9b231cd7b7e5c003025eccdcb5827. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 03E8C71A66AD6B321BC569B7B4A3F84B9A05BDECE8766DA692A5287FAD50F1DE.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2183 parent](initial/baseline/report.json) | 9 | 39 | 0 | 0 | 24.827 |
| [Fresh candidates](package/byte-check.json) | 10 | 38 | 0 | 0 | 25.205 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 42.135 |

The 48 candidates are unchanged. http_transport joins the nine earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The additional 150 controls come from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 295 equal and 38 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2183. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 853 to 874 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe checks scalar and tuple inputs to start, the empty getstat path and invalid tags, widths and options. No sockets are opened. Four independent fixtures exercise aliases, improper append, case and function failures, exact repeated bindings, arity guards, failed matches, exit, throw and exceptions before and inside protected calls. All exit codes and output bytes agree. Some independent helper and label layouts still differ. See [diagnostics](initial/package/).

[Initial build](initial/a-build.log) reported CS1503 when passing a raw call to the frame-tail helper. Resolve the continuation with its first operand already prepared. The [first successful compile](initial/b/report.json) matched 34/34 normalized functions and all file bytes. The [parent regression](initial/parent-focused.json) checks guarded column and catch frames. [Selected tests](selected-tests.txt) passed 834/834. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
