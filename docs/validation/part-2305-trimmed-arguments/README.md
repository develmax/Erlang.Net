# Part 2305 — Retiring stack slots and forwarding tuple arguments

Base b31cc90f514f2083acd1dac423ef237c1cbf1b59. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 402665b8df9db631b16519ecb0de06d55f3114ec7e913ad7f5347ad3c46d44c7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 36 | 12 | 0 | 0 | 21.206 |
| [Candidates](package/byte-check.json) | 36 | 12 | 0 | 0 | 22.555 |
| [Controls](controls/byte-check.json) | 173 | 0 | 0 | 0 | 36.467 |

In the main selection direct byte checks confirm 209 of 221 files. No complete file gained or lost. Controls below 260000 disassembly bytes include swap and trim, append under selection or lists built with tuple arity tests and swaps. One candidate worker and two control workers recompiled each selected path. [Part 2303](../part-2303-guarded-state-traversal/README.md) measured 838/850 separately.

[Outside this sample](extra/byte-check.json), beam_ssa_type was Different both before (21.483 s) and after (26.293 s). Each isolated pass recorded 0 Equal, 1 Different, 0 Unsupported and 0 SourceRejected. [Instruction count](extra/delta.json) advanced from 13 to 14 of 164 functions. Loaded all three images, ran opt_start/2 with the disabled analysis path and checked exports.

[Normalized functions](delta.json) rose from 1408 to 1411 of 1649. ttb_et gained label/2, label/4, mfa/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on a redundant move cycle, frame and prefix dispatch. [CS0119](initial/failed-compile.log) required a qualified pattern type. [First pass](initial/first/package/delta.json) omitted a call line when returning to the first source clause in physical order and [left the guarded cycle unchanged](initial/guarded-before.log). Carry the previous emitted location and check copy liveness after guarded frames have been trimmed. [Selected tests](combined-tests.json) passed 63/63. The [first assertion](initial/failed-line-test/focused-0.json) counted the function prologue, which the linked body excludes. The [targeted rerun](recheck.json) checks a line instruction immediately before each of the three local calls. Other selected tests passed without a rerun. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a rejected collector event in ttb_et and tuple expansion, live and retired slots, malformed input and append lengths one, four and five in swap_trim, plus a list guard and failure in checked_moves. Private ttb_et functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
