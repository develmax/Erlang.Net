# Part 2147 — Nested generators and callback state

Base 1aeca1f922c4f75036f15239d61d682184a4a0a6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. C# compiler SHA-256 8128CA64BC38DCE4822A1EC4BF4EF976399048C2D8D2892A3D6C1F7C82074665. Local SDK 10.0.400 and runtime 10.0.11 on 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2146 residual paths](package/byte-check.json) | 7 | 8 | 0 | 0 | 6.348 |
| [Prior matches](controls/byte-check.json) | 120 | 0 | 0 | 0 | 16.327 |

New complete files include beam_listing, inets_trace, megaco_codec_transform, instrument, ex1, snmpc_misc, pool. The two manifests cover 135 different paths. 127 matched, including all original twelve, the entire 48-file scout and the assembly control prim_eval. No previously equal file was lost. A further 1,231 release paths were outside the run.

## Comparison and diagnostics

Both reports were checked by reading the complete original and newly compiled files and comparing all bytes. The target comparison used independent output directories, distinct source and generated roots, and no compiler-result cache. The reference disassembly was reused with rank-opcode-differences.eval. [Function deltas](delta.json) count 212/308 normalized reference bodies against 121 on the parent and 0 losses within the 15 paths. See [first differences](differences.tsv) and [groups](groups.json) for residuals including extra local definitions. The groups are diagnostic leads.

The [early comparison](initial/h/report.json) of ex1 illustrates the limit of instruction checks. All 22 functions matched after normalization but the guard following a failed lower-bound comparison still needed its inferred minimum in Type. The correction also changed Code and the content-derived Attr. In beam_listing the map fact follows the tail of the final cons after a match. In dbg_istk a guarded induction on a local accumulator and all its recursive exits permits three lifted tuple generators to omit the mismatch and invalid-list branches. An unknown producer retains both.

## Execution and regression

[Windows ERTS](native/results.json) loaded and executed 13 pairs, covering ten release modules and three independent fixtures. The probes exercise state rotation, an isolated message loop, a missing file, nested generators, callbacks, failure propagation, invalid options and a map fold with two references to its accumulator. Live tracing and complete module behavior remain unverified.

[Initial checks](initial/) retain the parent failure, C# name resolution errors, intermediate corpus runs and the corrected fixture expectation. Both VMs returned {x,10} where the first probe expected the reverse. Of 1,418 cases, four failed. Three lost sibling generator identities and one needed the existing external function factory to inspect the literal table. The same scope error caused the temporary loss of dbg_wx_winman. All four passed [after correction](initial/repair-focused.log). The initial sys_core_inline probe and its independent fixture raised bad_generator because a stale capture displaced the accumulator. The corrected emitter uses the second mapfoldl result twice and keeps the rows in the frame. The first repair executed correctly but [failed disassembly](initial/n/diagnose.log). Layout and emission now consult the same automatic inlining setting. [Selected compiler checks](selected-tests.txt) passed 652/652. SDK layout, [source admission](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) checked. Only checksums changed in workflows. The cumulative full regression baseline remains Part 2129. The connected gate and uncached 1,366-file acceptance remain pending. Automatic inline cost estimates remain approximate.
