# Part 2148 — Closure ordering and recursive cursors

Base f17e99ded4769776fd01a3d7a13b78d154a3f382. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 4FC734C9D8DBE1E9F5EDC75BE98801E2FC17211B282C797F9C6A27044D2923BB, local SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2147 residuals](package/byte-check.json) | 8 | 0 | 0 | 0 | 4.645 |
| [Earlier matches](controls/byte-check.json) | 127 | 0 | 0 | 0 | 17.012 |

New whole-file matches are cth_conn_log, sys_core_inline, dbg_istk, dbg_wx_view, dialyzer_dot, dialyzer_typegraph, reltool_fgraph, erl_comment_scan. All 135 distinct paths matched, including the original twelve, the 48-file scout, the following 72 and three controls. prim_eval uses the assembly input. The two manifests exclude 1,231 paths. The reports record fresh compiler outputs in isolated directories with no result cache. A separate pass read every byte of both versions, checked status and recorded sizes and SHA-256 hashes.

## Instructions and behavior

The [normalized comparison](delta.json) covers 164/164 reference functions against 68 previously on these eight paths, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. Before the last fixes all 26 bodies of reltool_fgraph matched, while the inline failure was defined before lifted functions. The dbg_istk comparison also needed the lower bound from the term-order guard in the Type table. Neither normalized result alone establishes equality.

[Windows ERTS](native/results.json) loaded and ran 10 original/generated pairs in separate VMs. The checks cover the eight release paths and two fixtures. They include float updates and failures, process dictionary stack captures, inline options, empty dependency maps, invalid GUI input, logging option failures, comment and file scanning, graph serialization, improper list and numeric errors. They do not cover interactive GUI startup or complete module behavior.

## Local validation and retained failures

The [initial selection](initial/selected-tests.txt) passed 1,455 of 1,456. The [failure](initial/focused-775.log) in whole-module-matches-otp expected three moves. The parent passed this older assertion. The Windows compiler emits swap and retains the same line instruction. The test now requires the complete two call sequences, including the heap, map and explicit line operands. The emitter keeps the shared reference in X0 and spends one frame slot. [Independent Code chunk check](safe-comparison.json). The added cursor regression failed against the [parent](initial/parent-focused.log). [Final affected tests](selected-tests.txt) passed 515/515. The [initial runs](initial/) preserve compiler errors, intermediate byte reports, the probe argument expansion error and an incorrect expected stack length. The corrected probes passed on the references before comparing generated behavior.

The SDK layout tool, [source preflight](source-admission.json), [resource verification](source-resource.json), [MFA pins](mfa.json) and [readiness](readiness-result.json) were checked. Source plans include new partial files. Workflow changes are checksum-only. The full regression baseline remains Part 2129. The connected gate and final 1,366-path comparison are pending. Automatic inline budgets remain approximate.

## Next worklist

A separate [96-path baseline](scout/report.json) on the preceding local build [7A1A386B](scout/receipt.json) took 26.138 seconds. Equal 0, Different 96, Unsupported 0, SourceRejected 0. It covers the next 96 paths outside the 135. It predates the shared map construction fix. [Per-function evidence](scout/stats.json) has 1,098 of 2,558 normalized reference functions equal. [Groups](scout/groups.json) include 1,472 entries with extra definitions. Guard order and failure targets lead with 452 entries in 92 modules, followed by 332 frame position differences in 88 modules and 290 frame width or heap differences in 86 modules. The [historical queue](scout/pending.txt) is a selection aid. No current corpus total can be inferred from it.
