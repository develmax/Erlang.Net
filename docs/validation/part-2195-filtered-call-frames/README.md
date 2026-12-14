# Part 2195 — Filtered calls and timed continuations

Base ed34c51114043a34d61f111715581e6c9969457d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 844C14C28947C8EB6C6036DCA8FB3B89F14392F5E26C8A42106C2CBBF60D36D8.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2194 parent](initial/baseline/report.json) | 16 | 32 | 0 | 0 | 23.873 |
| [Fresh candidates](package/byte-check.json) | 17 | 31 | 0 | 0 | 32.448 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 51.306 |

The 48 candidates are unchanged. ct_slave joins the sixteen earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 302 equal and 31 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2194. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 1016 to 1032 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for six pairs in separate single-scheduler VMs. The release probe checks rejection on a non-distributed runtime and a local status message. It launches no nodes. The changed create_win/5 in dbg_wx_break_win still differs. A second release pair checks the unsupported type failure before any GUI creation. Independent fixtures cover list comparisons, stale messages, timeout evaluation, unknown return tags, numeric keys and malformed option rows. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[First iteration](initial/a/delta.json) matched 30/31 functions. A local two-atom selection carried an extra type annotation after all alternatives were known. The corrected emitter records the exhaustive selection. The [first OTP probe](initial/probes/ref-finite_replies-initial.log) disproved the assumed exception on a singleton integer key matching a float. The [first generated image](initial/probes/a-finite_replies-generated.log) raised case_clause where OTP returned found. The corrected proof follows beam_call_types for known keys and preserves exact comparison for a dynamic key. The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 679/679. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
