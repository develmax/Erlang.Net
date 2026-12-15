# Part 2284 — Guarded replies and record accumulator proofs

Base 51b8f3fc96b8cecdb092c370dd29350041b34f57. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4b66332a068b54d44e755dd3ba43520ba31ed798d78d4bc647eae1c8be25ea58. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 33 | 15 | 0 | 0 | 26.83 |
| [Candidates](package/byte-check.json) | 33 | 15 | 0 | 0 | 27.004 |
| [Controls](controls/byte-check.json) | 429 | 0 | 0 | 0 | 78.969 |

Direct byte checks confirm 462 of 477 files. No complete file gained or lost. Controls contain both select_val and is_tagged_tuple in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2278](../part-2278-tagged-effects/README.md) measured 835/850 separately.

[Normalized functions](delta.json) rose from 1367 to 1368 of 1649. ct_gen_conn gained do_start/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](restored-parent.json) on four slots and repeated shape tests. The first isolated test build failed in GenerateDepsFile because BuildProjectReferences=false left Erlang.Runtime.dll missing. Preserved [MSB4018](restored-build.log), populated the isolated path with the same dependencies and rebuilt. An initial test edit duplicated a preceding check. Restored the record exit check and repeated the enclosing test against both parent and candidate. The combined report uses the corrected [test run](restored-package.json). A producer with an unknown return must retain the shape check. [Selected tests](combined-tests.json) passed 137/137. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise successful and duplicate replies, scalar fallthrough, invalid flags and unexpected results, callbacks, missing processes and timeouts. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
