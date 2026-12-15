# Part 2278 — Tagged state callbacks and nested effect calls

Base ffa0db8d29be85bd02772188e9a1262a56247c23. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4bdbc583a20e53d0b9eea9f853655b811abf1cc4e6da983e4a3a91b363f8bf07. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 32 | 16 | 0 | 0 | 22.972 |
| [Candidates](package/byte-check.json) | 33 | 15 | 0 | 0 | 24.922 |
| [Controls](controls/byte-check.json) | 450 | 0 | 0 | 0 | 68.991 |
| [Other controls](remaining/byte-check.json) | 352 | 0 | 0 | 0 | 214.865 |

Direct byte checks confirm **835 of 850 files**. One gain, diameter_dist.beam, 14656 bytes, SHA-256 36e8ec194cd2ce781b7ced3778130ce07d44bba0d8dad3c6c0bdcb16617a4196. No loss against the parent candidates or the 802 controls. The first controls contain select_tuple_arity or both select_val and put_tuple2 in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled every selected path. The same compiler covered all three disjoint sets. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850. This run excludes 516 other release files. The prim_eval control uses its assembly input.

[Normalized functions](delta.json) rose from 1353 to 1355 of 1649. diameter_dist gained handle_cast/2, handle_info/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on excess frames and late tuple projection. A fallback which consumes the message prevents destructive projection. [Selected tests](combined-tests.json) passed 203/203. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise local and remote state changes, malformed generators, ETS updates, node events, payload dispatch, routing and hashes. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
